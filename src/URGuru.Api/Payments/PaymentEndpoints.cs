using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Payouts.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Payments;

public sealed class CheckoutOptions
{
    public const string SectionName = "Checkout";
    /// <summary>Seat hold / order expiry. Must be long enough to finish a hosted payment.</summary>
    public int SeatHoldMinutes { get; set; } = 15;
}

public sealed record CreateCheckoutOrderRequest(Guid BatchId);
public sealed record OrderPaymentDto(Guid Id, string Provider, decimal Amount, string Currency, string Status,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? VerifiedAtUtc);
public sealed record OrderResponse(Guid Id, Guid BatchId, string BatchName, Guid ClassId, string ClassTitle,
    decimal HourlyRate, decimal BillableHours, decimal Amount, string Currency, string Status,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? ExpiresAtUtc, IReadOnlyList<OrderPaymentDto> Payments);
public sealed record InitiatePaymentResponse(Guid PaymentId, Guid OrderId, string Provider,
    string ProviderTransactionId, string CheckoutUrl, IReadOnlyDictionary<string, string> CheckoutFields,
    decimal Amount, string Currency);
public sealed record PaymentStatusResponse(Guid PaymentId, Guid OrderId, string Status, string OrderStatus,
    decimal Amount, string Currency, DateTimeOffset? VerifiedAtUtc, bool EnrollmentActive);
public sealed record ReceiptResponse(string ReceiptNumber, Guid PaymentId, Guid OrderId, string StudentName,
    string ClassTitle, string BatchName, decimal HourlyRate, decimal BillableHours, decimal Amount, string Currency,
    string Provider, string ProviderTransactionId, DateTimeOffset PaidAtUtc, decimal RefundedAmount);
public sealed record CreateRefundRequest(Guid OrderId, string Reason, decimal? Amount);
public sealed record RefundResponse(Guid Id, Guid OrderId, Guid PaymentId, decimal Amount, string Reason,
    string Status, DateTimeOffset CreatedAtUtc, DateTimeOffset? ReviewedAtUtc, DateTimeOffset? ProcessedAtUtc,
    string? ExternalReference, string? InformationRequest = null);
public sealed record EarningsBatchRow(Guid BatchId, string BatchName, string ClassTitle, string BatchStatus,
    int PaidEnrollments, decimal GrossAmount, decimal CommissionAmount, decimal NetAmount, bool EligibleForPayout,
    decimal CompletedHours);
public sealed record EarningsSummaryResponse(string Currency, decimal? CurrentCommissionPercentage,
    decimal GrossAmount, decimal CommissionAmount, decimal NetAmount, decimal EligibleNetAmount,
    decimal PaidOutAmount, decimal AvailableBalance, decimal CompletedHours, IReadOnlyList<EarningsBatchRow> Batches);
public sealed record PayoutResponse(Guid Id, Guid TeacherProfileId, decimal Amount, string Currency, string Status,
    string? BankReference, DateTimeOffset? ProcessedAtUtc, DateTimeOffset CreatedAtUtc);

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var checkout = app.MapGroup("/api/v1/checkout/orders").WithTags("Payments").NoStore();
        checkout.MapPost("", CreateOrder).RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Produces<OrderResponse>(201).Produces<OrderResponse>(200).ProducesProblem(400).Produces(401)
            .Produces(403).ProducesProblem(404).ProducesProblem(409)
            .WithSummary("Create checkout order")
            .WithDescription("Server price snapshot + expiring seat hold. Re-posting for the same batch returns the open order.");
        checkout.MapGet("/{orderId:guid}", GetOrder).RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<OrderResponse>(200).Produces(401).ProducesProblem(404).WithSummary("Get order checkout details");

        var payments = app.MapGroup("/api/v1/payments").WithTags("Payments").NoStore();
        payments.MapPost("/{orderId:guid}/initiate", Initiate).RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Produces<InitiatePaymentResponse>(200).Produces(401).Produces(403).ProducesProblem(404)
            .ProducesProblem(409).ProducesProblem(503).WithSummary("Initiate gateway payment");
        payments.MapPost("/gateway/webhook", Webhook).AllowAnonymous()
            .Produces(200).ProducesProblem(400).Produces(401).ProducesProblem(503)
            .WithSummary("Receive verified gateway webhook")
            .WithDescription("Signed with X-Payment-Signature (HMAC-SHA256 of raw body). Idempotent per provider event id.");
        payments.MapGet("/{paymentId:guid}/status", Status).RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<PaymentStatusResponse>(200).Produces(401).ProducesProblem(404).WithSummary("Get payment status");
        payments.MapGet("/{paymentId:guid}/receipt", Receipt).RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<ReceiptResponse>(200).Produces(401).ProducesProblem(404).ProducesProblem(409)
            .WithSummary("View payment receipt");

        var student = app.MapGroup("/api/v1/students/me").WithTags("Payments").NoStore()
            .RequireAuthorization(AuthorizationPolicies.StudentOnly);
        student.MapGet("/payments", MyPayments).Produces<Classes.PagedResult<OrderResponse>>(200)
            .WithSummary("My payment history");
        student.MapGet("/refunds", MyRefunds).Produces<Classes.PagedResult<RefundResponse>>(200)
            .WithSummary("My refund requests");
        app.MapPost("/api/v1/refunds", RequestRefund).WithTags("Payments")
            .RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Produces<RefundResponse>(201).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409)
            .WithSummary("Request manual refund");

        var teacher = app.MapGroup("/api/v1/teacher/me").WithTags("Payments").NoStore()
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher);
        teacher.MapGet("/earnings", Earnings).Produces<EarningsSummaryResponse>(200).WithSummary("My earnings summary");
        teacher.MapGet("/payouts", MyPayouts).Produces<Classes.PagedResult<PayoutResponse>>(200)
            .WithSummary("My payout history");
        return app;
    }

    // ---------- pricing & seats ----------

    /// <summary>Billable hours across schedule occurrences inside the batch period (same rule as public fee display).</summary>
    public static decimal BillableHours(ClassBatch batch, IEnumerable<BatchSchedule> schedules)
    {
        decimal total = 0;
        foreach (var s in schedules)
        {
            var from = s.EffectiveFrom > batch.StartsOn ? s.EffectiveFrom : batch.StartsOn;
            var to = s.EffectiveTo.HasValue && s.EffectiveTo.Value < batch.EndsOn ? s.EffectiveTo.Value : batch.EndsOn;
            var hours = (decimal)(s.EndTime - s.StartTime).TotalHours;
            if (from > to || hours <= 0) continue;
            for (var d = from; d <= to; d = d.AddDays(1))
                if (d.DayOfWeek == s.DayOfWeek) total += hours;
        }
        return total;
    }

    public static Task<PricingPolicy?> ActivePolicyAsync(URGuruDbContext db, DateTimeOffset now, CancellationToken ct) =>
        db.PricingPolicies.AsNoTracking()
            .Where(p => p.IsActive && p.EffectiveFromUtc <= now && (p.EffectiveToUtc == null || p.EffectiveToUtc > now))
            .OrderByDescending(p => p.EffectiveFromUtc).FirstOrDefaultAsync(ct);

    /// <summary>Seats consumed by active enrollments plus unexpired holds of other students.</summary>
    public static async Task<int> OccupiedSeatsAsync(URGuruDbContext db, Guid batchId, DateTimeOffset now,
        Guid? excludeOrderId, CancellationToken ct)
    {
        var enrolled = await db.Enrollments.Where(e => e.BatchId == batchId && e.Status == EnrollmentStatus.Active)
            .Select(e => e.StudentId).Distinct().ToListAsync(ct);
        var held = await db.BatchSeatReservations.Where(r => r.BatchId == batchId && r.OrderId != excludeOrderId &&
                (r.Status == SeatReservationStatus.Confirmed ||
                 (r.Status == SeatReservationStatus.Pending && r.ExpiresAtUtc > now)))
            .Select(r => r.StudentId).Distinct().ToListAsync(ct);
        return enrolled.Union(held).Count();
    }

    private static IQueryable<ClassBatch> PurchasableBatches(URGuruDbContext db) =>
        db.ClassBatches.Where(b => (b.Status == BatchStatus.Scheduled || b.Status == BatchStatus.Ongoing) &&
            b.ClassOffering.Status == ClassStatus.Published &&
            db.TeacherProfiles.Any(t => t.Id == b.ClassOffering.TeacherProfileId &&
                t.VerificationStatus == VerificationStatus.Approved && t.IsPubliclyListed &&
                db.Users.Any(u => u.Id == t.UserId && u.IsActive && u.SuspendedAtUtc == null)));

    private static async Task<OrderResponse> ToResponseAsync(URGuruDbContext db, Order order, CancellationToken ct)
    {
        var info = await db.ClassBatches.AsNoTracking().Where(b => b.Id == order.BatchId)
            .Select(b => new { b.BatchName, b.ClassOfferingId, b.ClassOffering.Title }).SingleAsync(ct);
        var payments = await db.Payments.AsNoTracking().Where(p => p.OrderId == order.Id)
            .OrderBy(p => p.CreatedAtUtc)
            .Select(p => new OrderPaymentDto(p.Id, p.ProviderName, p.Amount, p.CurrencyCode, p.Status.ToString(),
                p.CreatedAtUtc, p.VerifiedAtUtc)).ToListAsync(ct);
        return new OrderResponse(order.Id, order.BatchId, info.BatchName, info.ClassOfferingId, info.Title,
            order.HourlyRateSnapshot, order.BillableHoursSnapshot, order.Amount, order.CurrencyCode,
            order.Status.ToString(), order.CreatedAtUtc, order.ExpiresAtUtc, payments);
    }

    /// <summary>Lazily expires a pending order whose hold lapsed and has no completed payment.</summary>
    private static async Task ExpireIfLapsedAsync(URGuruDbContext db, Order order, DateTimeOffset now, CancellationToken ct)
    {
        if (order.Status != OrderStatus.Pending || order.ExpiresAtUtc is null || order.ExpiresAtUtc > now) return;
        if (await db.Payments.AnyAsync(p => p.OrderId == order.Id && p.Status == PaymentStatus.Completed, ct)) return;
        order.Status = OrderStatus.Expired;
        foreach (var hold in await db.BatchSeatReservations
                     .Where(r => r.OrderId == order.Id && r.Status == SeatReservationStatus.Pending).ToListAsync(ct))
            hold.Status = SeatReservationStatus.Expired;
        await db.SaveChangesAsync(ct);
    }

    // ---------- handlers ----------

    private static async Task<IResult> CreateOrder(CreateCheckoutOrderRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, IOptions<CheckoutOptions> options, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return Results.Unauthorized();
        var student = await db.StudentProfileAsync(userId, ct);
        if (student is null) return ApiCommon.NotFound("Student profile");
        var now = time.GetUtcNow();
        var batch = await PurchasableBatches(db).Include(b => b.BatchSchedules)
            .SingleOrDefaultAsync(b => b.Id == request.BatchId, ct);
        if (batch is null) return ApiCommon.NotFound("Batch");
        if (await db.Enrollments.AnyAsync(e => e.BatchId == batch.Id && e.StudentId == student.Id &&
                e.Status == EnrollmentStatus.Active, ct))
            return ApiCommon.Problem(409, "Already enrolled", "You already have an active enrollment in this batch.");

        var open = await db.Orders.Where(o => o.StudentId == student.Id && o.BatchId == batch.Id &&
            o.Status == OrderStatus.Pending).OrderByDescending(o => o.CreatedAtUtc).FirstOrDefaultAsync(ct);
        if (open is not null)
        {
            await ExpireIfLapsedAsync(db, open, now, ct);
            if (open.Status == OrderStatus.Pending) return Results.Ok(await ToResponseAsync(db, open, ct));
        }

        var policy = await ActivePolicyAsync(db, now, ct);
        if (policy is null)
            return ApiCommon.Problem(409, "Pricing unavailable", "No active platform pricing policy is configured.");
        var hours = BillableHours(batch, batch.BatchSchedules);
        if (hours <= 0) return ApiCommon.Problem(409, "No billable sessions", "This batch has no billable schedule.");
        var capacity = Math.Min(batch.Capacity, policy.MaximumBatchCapacity);
        if (await OccupiedSeatsAsync(db, batch.Id, now, null, ct) >= capacity)
            return ApiCommon.Problem(409, "Batch full", "No seats are available in this batch.");

        var expires = now.AddMinutes(Math.Clamp(options.Value.SeatHoldMinutes, 5, 120));
        var order = new Order
        {
            Id = Guid.NewGuid(), StudentId = student.Id, BatchId = batch.Id, PricingPolicyId = policy.Id,
            HourlyRateSnapshot = policy.HourlyRate, BillableHoursSnapshot = hours,
            Amount = Math.Round(policy.HourlyRate * hours, 2, MidpointRounding.AwayFromZero),
            CurrencyCode = "LKR", Status = OrderStatus.Pending, CreatedAtUtc = now, ExpiresAtUtc = expires
        };
        db.Orders.Add(order);
        db.BatchSeatReservations.Add(new BatchSeatReservation
        {
            Id = Guid.NewGuid(), StudentId = student.Id, BatchId = batch.Id, OrderId = order.Id,
            Status = SeatReservationStatus.Pending, ExpiresAtUtc = expires, CreatedAtUtc = now
        });
        // Touch the batch so its row version serialises concurrent seat holds (optimistic concurrency).
        batch.UpdatedAtUtc = now;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            return ApiCommon.Problem(409, "Seat hold conflict", "Seats changed while reserving. Please retry.");
        }
        return Results.Created($"/api/v1/checkout/orders/{order.Id}", await ToResponseAsync(db, order, ct));
    }

    private static async Task<Order?> VisibleOrderAsync(URGuruDbContext db, ClaimsPrincipal principal, Guid orderId,
        CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return null;
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null) return null;
        if (principal.IsAdmin()) return order;
        var student = await db.StudentProfileAsync(userId, ct);
        return student is not null && order.StudentId == student.Id ? order : null;
    }

    private static async Task<IResult> GetOrder(Guid orderId, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var order = await VisibleOrderAsync(db, principal, orderId, ct);
        if (order is null) return ApiCommon.NotFound("Order");
        await ExpireIfLapsedAsync(db, order, time.GetUtcNow(), ct);
        return Results.Ok(await ToResponseAsync(db, order, ct));
    }

    private static async Task<IResult> Initiate(Guid orderId, ClaimsPrincipal principal, URGuruDbContext db,
        IPaymentGateway gateway, TimeProvider time, CancellationToken ct)
    {
        var student = await db.StudentProfileAsync(principal.UserId() ?? Guid.Empty, ct);
        var order = student is null ? null
            : await db.Orders.SingleOrDefaultAsync(o => o.Id == orderId && o.StudentId == student.Id, ct);
        if (order is null) return ApiCommon.NotFound("Order");
        var now = time.GetUtcNow();
        await ExpireIfLapsedAsync(db, order, now, ct);
        if (order.Status != OrderStatus.Pending)
            return ApiCommon.Problem(409, "Order not payable", $"Order is {order.Status}.");
        if (await db.Payments.AnyAsync(p => p.OrderId == order.Id && p.Status == PaymentStatus.Completed, ct))
            return ApiCommon.Problem(409, "Already paid", "This order already has a verified payment.");
        if (!gateway.IsAvailable) return ApiCommon.Problem(503, "Payment gateway unavailable");

        var payment = new Payment
        {
            Id = Guid.NewGuid(), OrderId = order.Id, ProviderName = gateway.ProviderName, Amount = order.Amount,
            CurrencyCode = order.CurrencyCode, Status = PaymentStatus.Pending, CreatedAtUtc = now
        };
        var classTitle = await db.ClassBatches.Where(b => b.Id == order.BatchId)
            .Select(b => b.ClassOffering.Title + " - " + b.BatchName).SingleAsync(ct);
        var initiation = await gateway.InitiateAsync(new PaymentInitiationRequest(order.Id, payment.Id, order.Amount,
            order.CurrencyCode, ApiCommon.Truncate(classTitle, 120)), ct);
        payment.ProviderTransactionId = initiation.ProviderTransactionId;
        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new InitiatePaymentResponse(payment.Id, order.Id, gateway.ProviderName,
            initiation.ProviderTransactionId, initiation.CheckoutUrl, initiation.CheckoutFields, payment.Amount,
            payment.CurrencyCode));
    }

    private static async Task<IResult> Webhook(HttpRequest request, URGuruDbContext db, IPaymentGateway gateway,
        TimeProvider time, ILoggerFactory loggers, CancellationToken ct)
    {
        if (!gateway.IsAvailable) return ApiCommon.Problem(503, "Payment gateway unavailable");
        using var reader = new StreamReader(request.Body);
        var raw = await reader.ReadToEndAsync(ct);
        if (raw.Length > 64 * 1024) return ApiCommon.Problem(400, "Payload too large");
        if (!gateway.VerifyWebhookSignature(raw, request.Headers["X-Payment-Signature"].FirstOrDefault()))
            return Results.Unauthorized();
        var evt = gateway.ParseWebhook(raw);
        if (evt is null) return ApiCommon.Problem(400, "Malformed event");
        var log = loggers.CreateLogger("PaymentWebhook");
        var now = time.GetUtcNow();

        if (await db.PaymentEvents.AnyAsync(e => e.ProviderName == gateway.ProviderName &&
                e.ProviderEventId == evt.EventId, ct))
            return Results.Ok(new { status = "duplicate" });

        var record = new PaymentEvent
        {
            Id = Guid.NewGuid(), ProviderName = gateway.ProviderName, ProviderEventId = evt.EventId,
            EventType = ApiCommon.Truncate(evt.EventType, 100), ReceivedAtUtc = now
        };
        db.PaymentEvents.Add(record);
        var payment = await db.Payments.Include(p => p.Order).SingleOrDefaultAsync(p =>
            p.ProviderName == gateway.ProviderName && p.ProviderTransactionId == evt.ProviderTransactionId, ct);
        string outcome;
        if (payment is null)
        {
            record.ProcessingStatus = PaymentEventProcessingStatus.Ignored;
            outcome = "ignored";
        }
        else
        {
            record.PaymentId = payment.Id;
            outcome = await ApplyAsync(db, payment, evt, now, log, ct);
            record.ProcessingStatus = outcome == "processed" ? PaymentEventProcessingStatus.Processed
                : outcome == "rejected" ? PaymentEventProcessingStatus.Failed : PaymentEventProcessingStatus.Ignored;
        }
        record.ProcessedAtUtc = now;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // A concurrent delivery of the same event won the unique (provider, event id) index.
            db.ChangeTracker.Clear();
            if (await db.PaymentEvents.AsNoTracking().AnyAsync(e =>
                    e.ProviderName == gateway.ProviderName && e.ProviderEventId == evt.EventId, CancellationToken.None))
                return Results.Ok(new { status = "duplicate" });
            throw;
        }
        return Results.Ok(new { status = outcome });
    }

    private static async Task<string> ApplyAsync(URGuruDbContext db, Payment payment, PaymentWebhookEvent evt,
        DateTimeOffset now, ILogger log, CancellationToken ct)
    {
        if (payment.Status != PaymentStatus.Pending) return "ignored";
        var order = payment.Order;
        var studentUserId = await db.StudentProfiles.Where(s => s.Id == order.StudentId).Select(s => s.UserId)
            .SingleAsync(ct);
        if (evt.Status == "Failed")
        {
            payment.Status = PaymentStatus.Failed;
            db.Notify(studentUserId, "PaymentFailed", "Payment failed",
                "Your payment could not be completed. You can retry before your seat hold expires.", "Order", order.Id, now);
            return "processed";
        }
        if (evt.Amount != payment.Amount ||
            !string.Equals(evt.CurrencyCode, payment.CurrencyCode, StringComparison.OrdinalIgnoreCase))
        {
            log.LogWarning("Payment {PaymentId} webhook amount/currency mismatch", payment.Id);
            db.Audit(null, "PaymentAmountMismatch", "Payment", payment.Id,
                "Gateway amount or currency did not match the order snapshot; not applied.",
                after: new { evt.Amount, evt.CurrencyCode, Expected = payment.Amount }, at: now);
            return "rejected";
        }

        payment.Status = PaymentStatus.Completed;
        payment.VerifiedAtUtc = now;
        var batch = await db.ClassBatches.Include(b => b.ClassOffering).SingleAsync(b => b.Id == order.BatchId, ct);
        var policy = await db.PricingPolicies.AsNoTracking().SingleAsync(p => p.Id == order.PricingPolicyId, ct);
        var capacity = Math.Min(batch.Capacity, policy.MaximumBatchCapacity);
        var canEnroll = order.Status == OrderStatus.Pending && batch.Status != BatchStatus.Cancelled &&
                        await OccupiedSeatsAsync(db, batch.Id, now, order.Id, ct) < capacity;
        if (!canEnroll)
        {
            db.Audit(null, "PaymentRequiresManualRefund", "Order", order.Id,
                "Verified payment received for an order that can no longer be fulfilled (expired, cancelled or full).",
                after: new { PaymentId = payment.Id, OrderStatus = order.Status.ToString() }, at: now);
            db.Notify(studentUserId, "PaymentNeedsReview", "Payment received – under review",
                "We received your payment but the seat is no longer available. Our team will contact you about a refund.",
                "Order", order.Id, now);
            return "processed";
        }

        order.Status = OrderStatus.Paid;
        foreach (var hold in await db.BatchSeatReservations.Where(r => r.OrderId == order.Id).ToListAsync(ct))
            hold.Status = SeatReservationStatus.Confirmed;
        db.Enrollments.Add(new Enrollment
        {
            Id = Guid.NewGuid(), StudentId = order.StudentId, BatchId = order.BatchId, OrderId = order.Id,
            Status = EnrollmentStatus.Active, AccessStartsAtUtc = now, EnrolledAtUtc = now
        });
        var commission = Math.Round(order.Amount * policy.CommissionPercentage / 100m, 2, MidpointRounding.AwayFromZero);
        db.TeacherEarnings.Add(new TeacherEarning
        {
            Id = Guid.NewGuid(), TeacherProfileId = batch.ClassOffering.TeacherProfileId, BatchId = batch.Id,
            OrderId = order.Id, EligibleCompletedHours = order.BillableHoursSnapshot, GrossAmount = order.Amount,
            CommissionAmount = commission, NetAmount = order.Amount - commission,
            Status = TeacherEarningStatus.Accrued, CalculatedAtUtc = now
        });
        db.Post("Order", order.Id, now,
            (LedgerAccounts.GatewayClearing, order.Amount, 0),
            (LedgerAccounts.TeacherPayable, 0, order.Amount - commission),
            (LedgerAccounts.PlatformCommission, 0, commission));
        db.Notify(studentUserId, "EnrollmentConfirmed", $"Enrolled: {batch.ClassOffering.Title}",
            $"Payment verified. You are enrolled in '{batch.BatchName}'.", "ClassBatch", batch.Id, now);
        var teacherUserId = await db.TeacherProfiles.Where(t => t.Id == batch.ClassOffering.TeacherProfileId)
            .Select(t => t.UserId).SingleAsync(ct);
        db.Notify(teacherUserId, "NewEnrollment", "New student enrolled",
            $"A student enrolled in '{batch.BatchName}'.", "ClassBatch", batch.Id, now);
        db.Audit(null, "PaymentVerified", "Payment", payment.Id, "Gateway payment verified; enrollment activated.",
            after: new { OrderId = order.Id, payment.Amount }, at: now);
        return "processed";
    }

    private static async Task<(Payment? Payment, Order? Order)> VisiblePaymentAsync(URGuruDbContext db,
        ClaimsPrincipal principal, Guid paymentId, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null) return (null, null);
        var order = await VisibleOrderAsync(db, principal, payment.OrderId, ct);
        return order is null ? (null, null) : (payment, order);
    }

    private static async Task<IResult> Status(Guid paymentId, ClaimsPrincipal principal, URGuruDbContext db,
        CancellationToken ct)
    {
        var (payment, order) = await VisiblePaymentAsync(db, principal, paymentId, ct);
        if (payment is null || order is null) return ApiCommon.NotFound("Payment");
        var enrolled = await db.Enrollments.AnyAsync(e => e.OrderId == order.Id && e.Status == EnrollmentStatus.Active, ct);
        return Results.Ok(new PaymentStatusResponse(payment.Id, order.Id, payment.Status.ToString(),
            order.Status.ToString(), payment.Amount, payment.CurrencyCode, payment.VerifiedAtUtc, enrolled));
    }

    private static async Task<IResult> Receipt(Guid paymentId, ClaimsPrincipal principal, URGuruDbContext db,
        CancellationToken ct)
    {
        var (payment, order) = await VisiblePaymentAsync(db, principal, paymentId, ct);
        if (payment is null || order is null) return ApiCommon.NotFound("Payment");
        if (payment.Status is not (PaymentStatus.Completed or PaymentStatus.Refunded) || payment.VerifiedAtUtc is null)
            return ApiCommon.Problem(409, "No receipt", "Receipts are only available for verified payments.");
        var info = await (from b in db.ClassBatches.AsNoTracking()
                          join sp in db.StudentProfiles.AsNoTracking() on order.StudentId equals sp.Id
                          join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
                          where b.Id == order.BatchId
                          select new { b.BatchName, b.ClassOffering.Title, u.FullName }).SingleAsync(ct);
        var refunded = await db.Refunds.Where(r => r.PaymentId == payment.Id && r.Status == RefundStatus.Processed)
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
        return Results.Ok(new ReceiptResponse($"URG-{payment.VerifiedAtUtc:yyyyMMdd}-{payment.Id.ToString("N")[..8].ToUpperInvariant()}",
            payment.Id, order.Id, info.FullName, info.Title, info.BatchName, order.HourlyRateSnapshot,
            order.BillableHoursSnapshot, payment.Amount, payment.CurrencyCode, payment.ProviderName,
            payment.ProviderTransactionId, payment.VerifiedAtUtc.Value, refunded));
    }

    private static async Task<IResult> MyPayments(int? page, int? pageSize, ClaimsPrincipal principal,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var student = await db.StudentProfileAsync(principal.UserId() ?? Guid.Empty, ct);
        if (student is null) return ApiCommon.NotFound("Student profile");
        var query = db.Orders.AsNoTracking().Where(o => o.StudentId == student.Id);
        var total = await query.CountAsync(ct);
        var orders = await query.OrderByDescending(o => o.CreatedAtUtc).ThenBy(o => o.Id)
            .Skip((p - 1) * size).Take(size).ToListAsync(ct);
        var items = new List<OrderResponse>();
        foreach (var order in orders) items.Add(await ToResponseAsync(db, order, ct));
        return Results.Ok(new Classes.PagedResult<OrderResponse>(items, p, size, total,
            (int)Math.Ceiling(total / (double)size)));
    }

    internal static RefundResponse ToRefund(Refund r) => new(r.Id, r.OrderId, r.PaymentId, r.Amount, r.Reason,
        r.Status.ToString(), r.CreatedAtUtc, r.ReviewedAtUtc, r.ProcessedAtUtc, r.ExternalReference, r.InformationRequest);

    private static async Task<IResult> RequestRefund(CreateRefundRequest request, ClaimsPrincipal principal,
        URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return Results.Unauthorized();
        var student = await db.StudentProfileAsync(userId, ct);
        if (student is null) return ApiCommon.NotFound("Order");
        var reason = ApiCommon.Clean(request.Reason);
        if (reason is null || reason.Length > 1000)
            return ApiCommon.Problem(400, "Reason required", "A refund reason (max 1000) is required.");
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == request.OrderId && o.StudentId == student.Id, ct);
        if (order is null) return ApiCommon.NotFound("Order");
        var payment = await db.Payments.Where(p => p.OrderId == order.Id && p.Status == PaymentStatus.Completed)
            .OrderBy(p => p.VerifiedAtUtc).FirstOrDefaultAsync(ct);
        if (payment is null) return ApiCommon.Problem(409, "Not refundable", "Only verified payments can be refunded.");
        var refunds = await db.Refunds.Where(r => r.OrderId == order.Id).ToListAsync(ct);
        if (refunds.Any(r => r.Status is RefundStatus.Requested or RefundStatus.InformationRequested or RefundStatus.Approved))
            return ApiCommon.Problem(409, "Refund in progress", "A refund request for this order is already open.");
        var remaining = payment.Amount - refunds.Where(r => r.Status == RefundStatus.Processed).Sum(r => r.Amount);
        var amount = request.Amount ?? remaining;
        if (amount <= 0 || amount > remaining || decimal.Round(amount, 2) != amount)
            return ApiCommon.Problem(400, "Invalid amount", $"Amount must be between 0.01 and {remaining:0.00}.");
        var now = time.GetUtcNow();
        var refund = new Refund
        {
            Id = Guid.NewGuid(), OrderId = order.Id, PaymentId = payment.Id, RequestedByUserId = userId,
            Reason = reason, Amount = amount, Status = RefundStatus.Requested, CreatedAtUtc = now
        };
        db.Refunds.Add(refund);
        db.Audit(userId, "RefundRequested", "Refund", refund.Id, $"Refund of {amount:0.00} requested.",
            after: ToRefund(refund), at: now);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/students/me/refunds", ToRefund(refund));
    }

    private static async Task<IResult> MyRefunds(int? page, int? pageSize, ClaimsPrincipal principal,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var userId = principal.UserId() ?? Guid.Empty;
        var rows = await db.Refunds.AsNoTracking().Where(r => r.RequestedByUserId == userId)
            .OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id).ToPagedAsync(p, size, ct);
        return Results.Ok(new Classes.PagedResult<RefundResponse>(rows.Items.Select(ToRefund).ToList(), rows.Page,
            rows.PageSize, rows.TotalCount, rows.TotalPages));
    }

    /// <summary>
    /// Earnings become payout-eligible once their batch is Completed or past its end date (paid, delivered hours).
    /// </summary>
    internal static async Task<EarningsSummaryResponse> EarningsForAsync(URGuruDbContext db, Guid teacherProfileId,
        DateTimeOffset now, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var earnings = await (from e in db.TeacherEarnings.AsNoTracking()
                              join b in db.ClassBatches.AsNoTracking() on e.BatchId equals b.Id
                              where e.TeacherProfileId == teacherProfileId && e.Status != TeacherEarningStatus.Voided
                              select new { e, b.BatchName, b.ClassOffering.Title, b.Status, b.EndsOn }).ToListAsync(ct);
        var batchIds = earnings.Select(x => x.e.BatchId).Distinct().ToList();
        var sessions = await db.LiveSessions.AsNoTracking()
            .Where(s => batchIds.Contains(s.BatchId) && s.Status == LiveSessionStatus.Completed)
            .Select(s => new { s.BatchId, s.ActualStartAtUtc, s.ActualEndAtUtc, s.ScheduledStartAtUtc, s.ScheduledEndAtUtc })
            .ToListAsync(ct);
        // Delivered hours are clamped to the scheduled window: early starts and overruns are not payable.
        decimal HoursFor(Guid batchId) => sessions.Where(s => s.BatchId == batchId).Sum(s =>
        {
            var from = s.ActualStartAtUtc is { } a && a > s.ScheduledStartAtUtc ? a : s.ScheduledStartAtUtc;
            var to = s.ActualEndAtUtc is { } e && e < s.ScheduledEndAtUtc ? e : s.ScheduledEndAtUtc;
            return to > from ? (decimal)(to - from).TotalHours : 0m;
        });
        var rows = earnings.GroupBy(x => x.e.BatchId).Select(g =>
        {
            var first = g.First();
            var eligible = first.Status == BatchStatus.Completed || first.EndsOn < today;
            return new EarningsBatchRow(g.Key, first.BatchName, first.Title, first.Status.ToString(), g.Count(),
                g.Sum(x => x.e.GrossAmount), g.Sum(x => x.e.CommissionAmount), g.Sum(x => x.e.NetAmount), eligible,
                Math.Round(HoursFor(g.Key), 2));
        }).OrderBy(r => r.ClassTitle).ThenBy(r => r.BatchName).ToList();
        var paidOut = await db.TeacherPayouts.Where(p => p.TeacherProfileId == teacherProfileId &&
            p.Status == TeacherPayoutStatus.Processed).SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var eligibleNet = rows.Where(r => r.EligibleForPayout).Sum(r => r.NetAmount);
        var policy = await ActivePolicyAsync(db, now, ct);
        return new EarningsSummaryResponse("LKR", policy?.CommissionPercentage, rows.Sum(r => r.GrossAmount),
            rows.Sum(r => r.CommissionAmount), rows.Sum(r => r.NetAmount), eligibleNet, paidOut,
            Math.Max(0, eligibleNet - paidOut), rows.Sum(r => r.CompletedHours), rows);
    }

    private static async Task<IResult> Earnings(ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time,
        CancellationToken ct)
    {
        var teacher = await db.ApprovedTeacherAsync(principal.UserId() ?? Guid.Empty, ct);
        if (teacher is null) return ApiCommon.NotFound("Teacher profile");
        return Results.Ok(await EarningsForAsync(db, teacher.Id, time.GetUtcNow(), ct));
    }

    internal static PayoutResponse ToPayout(TeacherPayout p) => new(p.Id, p.TeacherProfileId, p.Amount,
        p.CurrencyCode, p.Status.ToString(), p.BankReference, p.ProcessedAtUtc, p.CreatedAtUtc);

    private static async Task<IResult> MyPayouts(int? page, int? pageSize, ClaimsPrincipal principal,
        URGuruDbContext db, CancellationToken ct)
    {
        if (!ApiCommon.TryPage(page, pageSize, out var p, out var size, out var error)) return error!;
        var teacher = await db.ApprovedTeacherAsync(principal.UserId() ?? Guid.Empty, ct);
        if (teacher is null) return ApiCommon.NotFound("Teacher profile");
        var rows = await db.TeacherPayouts.AsNoTracking().Where(x => x.TeacherProfileId == teacher.Id)
            .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).ToPagedAsync(p, size, ct);
        return Results.Ok(new Classes.PagedResult<PayoutResponse>(rows.Items.Select(ToPayout).ToList(), rows.Page,
            rows.PageSize, rows.TotalCount, rows.TotalPages));
    }
}
