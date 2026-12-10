using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Notifications.Domain;
using URGuru.Modules.Payouts.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Payments;

public sealed class PaymentService(
    URGuruDbContext db,
    IPaymentGateway paymentGateway,
    IOptions<CommercePolicyOptions> policyOptions,
    UserManager<ApplicationUser> userManager,
    TimeProvider clock,
    ILogger<PaymentService> logger,
    IOptions<PaymentSimulationOptions>? simulationOptions = null,
    IHostEnvironment? hostEnvironment = null,
    IConfiguration? configuration = null)
{
    public const string LocalDemoProviderName = "LocalDemoSimulator";
    public const string AccountCashClearing = "CASH_CLEARING";
    public const string AccountTuitionGmvLiability = "TUITION_GMV_LIABILITY";
    public const string AccountPlatformCommissionRevenue = "PLATFORM_COMMISSION_REVENUE";
    public const string AccountTeacherEarningsPayable = "TEACHER_EARNINGS_PAYABLE";
    public const string AccountUnallocatedReconciliationLiability = "UNALLOCATED_RECONCILIATION_LIABILITY";
    public const string AccountRefundPayable = "REFUND_PAYABLE";

    private static readonly SemaphoreSlim CheckoutGate = new(1, 1);
    private static readonly JsonSerializerOptions AuditJsonOpts = new(JsonSerializerDefaults.Web);

    private CommercePolicyOptions Policy => policyOptions.Value;

    // MVP-07-001: POST /api/v1/checkout/orders
    public async Task<IResult> CreateCheckoutOrderAsync(
        ClaimsPrincipal principal,
        CreateCheckoutOrderRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var studentCtx = await ResolveActiveStudentAsync(principal, ct);
        if (studentCtx is null)
            return Problem(StatusCodes.Status404NotFound, "Active student profile not found.");

        if (request.BatchId == Guid.Empty)
            return Problem(StatusCodes.Status400BadRequest, "BatchId is required.");

        var clientRequestId = string.IsNullOrWhiteSpace(request.ClientRequestId)
            ? null
            : request.ClientRequestId.Trim();
        if (clientRequestId?.Length > 100)
            return Problem(StatusCodes.Status400BadRequest, "ClientRequestId cannot exceed 100 characters.");

        // UG-RULE-039: Free demo videos must never create a paid order or entitlement
        var isDemoId = await db.DemoVideos.AsNoTracking().AnyAsync(d => d.Id == request.BatchId, ct);
        if (isDemoId)
        {
            return Problem(
                StatusCodes.Status422UnprocessableEntity,
                "Free demo previews cannot create a paid checkout order or entitlement.");
        }

        await CheckoutGate.WaitAsync(ct);
        try
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
                : null;

            var nowUtc = clock.GetUtcNow();
            await ExpireStaleBatchHoldsInternalAsync(request.BatchId, studentCtx.Value.Student.Id, nowUtc, ct);

            if (clientRequestId is not null)
            {
                var existingByKey = await db.Orders.AsNoTracking()
                    .FirstOrDefaultAsync(o => o.StudentId == studentCtx.Value.Student.Id && o.ClientRequestId == clientRequestId, ct);
                if (existingByKey is not null)
                {
                    if (existingByKey.BatchId != request.BatchId)
                    {
                        return Problem(StatusCodes.Status409Conflict, "ClientRequestId was already used for a different batch.");
                    }
                    if (tx is not null) await tx.CommitAsync(ct);
                    var dto = await BuildOrderDetailDtoAsync(existingByKey.Id, resumedExisting: true, nowUtc, ct);
                    return Results.Ok(dto);
                }
            }

            var batch = await db.ClassBatches
                .Include(b => b.ClassOffering)
                .Include(b => b.BatchSchedules)
                .FirstOrDefaultAsync(b => b.Id == request.BatchId, ct);

            if (batch is null)
                return Problem(StatusCodes.Status404NotFound, "Class batch not found.");

            var teacher = await (
                from tp in db.TeacherProfiles.AsNoTracking()
                join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
                where tp.Id == batch.ClassOffering.TeacherProfileId
                select new { tp, u }
            ).FirstOrDefaultAsync(ct);

            if (teacher is null ||
                batch.ClassOffering.Status != ClassStatus.Published ||
                batch.Status is not (BatchStatus.Scheduled or BatchStatus.Ongoing) ||
                teacher.tp.VerificationStatus != VerificationStatus.Approved ||
                !teacher.tp.IsPublished ||
                !teacher.u.IsActive ||
                teacher.u.SuspendedAtUtc is not null)
            {
                return Problem(
                    StatusCodes.Status422UnprocessableEntity,
                    "Selected class batch is not currently eligible for enrollment.");
            }

            var today = DateOnly.FromDateTime(nowUtc.UtcDateTime);
            if (batch.EndsOn < today)
            {
                return Problem(StatusCodes.Status422UnprocessableEntity, "Selected class batch has already ended.");
            }

            var alreadyEnrolled = await db.Enrollments.AsNoTracking()
                .AnyAsync(e => e.BatchId == batch.Id &&
                               e.StudentId == studentCtx.Value.Student.Id &&
                               e.Status == EnrollmentStatus.Active, ct);
            if (alreadyEnrolled)
            {
                return Problem(StatusCodes.Status409Conflict, "You already have an active enrollment in this batch.");
            }

            // Reuse existing unexpired Pending order & seat hold for the same (StudentId, BatchId)
            var existingPendingOrder = await db.Orders
                .FirstOrDefaultAsync(o =>
                    o.StudentId == studentCtx.Value.Student.Id &&
                    o.BatchId == batch.Id &&
                    o.Status == OrderStatus.Pending &&
                    o.ExpiresAtUtc != null &&
                    o.ExpiresAtUtc > nowUtc, ct);

            if (existingPendingOrder is not null)
            {
                var activeHold = await db.BatchSeatReservations.AsNoTracking()
                    .AnyAsync(r => r.OrderId == existingPendingOrder.Id &&
                                   r.Status == SeatReservationStatus.Pending &&
                                   r.ExpiresAtUtc > nowUtc, ct);
                if (activeHold)
                {
                    if (tx is not null) await tx.CommitAsync(ct);
                    var resumedDto = await BuildOrderDetailDtoAsync(existingPendingOrder.Id, resumedExisting: true, nowUtc, ct);
                    return Results.Ok(resumedDto);
                }
            }

            var (totalSessions, billableHours) = CalculateBillableHours(batch);
            if (billableHours <= 0m)
            {
                return Problem(
                    StatusCodes.Status422UnprocessableEntity,
                    "Batch has zero billable scheduled hours and cannot create a paid checkout order.");
            }

            var activePolicy = await db.PricingPolicies.AsNoTracking()
                .Where(p => p.IsActive &&
                            p.EffectiveFromUtc <= nowUtc &&
                            (p.EffectiveToUtc == null || p.EffectiveToUtc > nowUtc))
                .OrderByDescending(p => p.EffectiveFromUtc)
                .FirstOrDefaultAsync(ct);

            if (activePolicy is null)
            {
                return Problem(
                    StatusCodes.Status503ServiceUnavailable,
                    "No active platform pricing policy is currently configured.");
            }

            decimal hourlyRate = batch.ClassOffering.ProposedHourlyRate ?? activePolicy.HourlyRate;
            if (hourlyRate <= 0m)
            {
                return Problem(
                    StatusCodes.Status422UnprocessableEntity,
                    "Configured hourly rate must be greater than zero for paid class checkout.");
            }

            var maxCapacity = Math.Clamp(Math.Min(batch.Capacity, activePolicy.MaximumBatchCapacity), 1, 20);
            var occupiedStudentIds = await db.Enrollments.AsNoTracking()
                .Where(e => e.BatchId == batch.Id && e.Status == EnrollmentStatus.Active)
                .Select(e => e.StudentId)
                .Distinct()
                .ToListAsync(ct);

            var occupiedSet = occupiedStudentIds.ToHashSet();
            var reservedStudentIds = await db.BatchSeatReservations.AsNoTracking()
                .Where(r => r.BatchId == batch.Id &&
                            r.Status == SeatReservationStatus.Pending &&
                            r.ExpiresAtUtc > nowUtc)
                .Select(r => r.StudentId)
                .Distinct()
                .ToListAsync(ct);

            var netReserved = reservedStudentIds.Count(id => !occupiedSet.Contains(id));
            if (occupiedSet.Count + netReserved >= maxCapacity)
            {
                return Problem(StatusCodes.Status409Conflict, "No seats are currently available in this batch.");
            }

            var subtotal = decimal.Round(hourlyRate * billableHours, 2, MidpointRounding.AwayFromZero);
            var platformFee = decimal.Round(Math.Max(0m, Policy.PlatformFeeAmount ?? 0m), 2, MidpointRounding.AwayFromZero);
            var taxAmount = Policy.TaxRatePercent.HasValue && Policy.TaxRatePercent.Value > 0m
                ? decimal.Round(subtotal * (Policy.TaxRatePercent.Value / 100m), 2, MidpointRounding.AwayFromZero)
                : 0m;
            var totalAmount = subtotal + platformFee + taxAmount;

            if (totalAmount <= 0m)
            {
                return Problem(StatusCodes.Status422UnprocessableEntity, "Calculated checkout order total must be positive.");
            }

            var expiresAtUtc = nowUtc.AddMinutes(Policy.EffectiveReservationMinutes);
            var order = new Order
            {
                Id = Guid.NewGuid(),
                StudentId = studentCtx.Value.Student.Id,
                BatchId = batch.Id,
                PricingPolicyId = activePolicy.Id,
                HourlyRateSnapshot = hourlyRate,
                BillableHoursSnapshot = billableHours,
                TotalSessionsSnapshot = totalSessions,
                SubtotalAmount = subtotal,
                PlatformFeeAmount = platformFee,
                TaxAmount = taxAmount,
                Amount = totalAmount,
                CurrencyCode = "LKR",
                ClassTitleSnapshot = batch.ClassOffering.Title,
                BatchNameSnapshot = batch.BatchName,
                AccessStartsOnSnapshot = batch.StartsOn,
                AccessEndsOnSnapshot = batch.EndsOn,
                RefundTermsSnapshot = Policy.GetRefundTermsDisclosure(),
                ClientRequestId = clientRequestId,
                Status = OrderStatus.Pending,
                CreatedAtUtc = nowUtc,
                ExpiresAtUtc = expiresAtUtc
            };

            var reservation = new BatchSeatReservation
            {
                Id = Guid.NewGuid(),
                StudentId = studentCtx.Value.Student.Id,
                BatchId = batch.Id,
                OrderId = order.Id,
                Status = SeatReservationStatus.Pending,
                CreatedAtUtc = nowUtc,
                ExpiresAtUtc = expiresAtUtc
            };

            db.Orders.Add(order);
            db.BatchSeatReservations.Add(reservation);

            AddAudit(
                studentCtx.Value.User.Id,
                "CheckoutOrderCreated",
                "Order",
                order.Id.ToString(),
                $"Created checkout order for batch {batch.Id} ({order.CurrencyCode} {order.Amount:0.00}).",
                null,
                new { order.Id, order.BatchId, order.Amount, order.CurrencyCode, ReservationId = reservation.Id, order.ExpiresAtUtc },
                httpContext.TraceIdentifier,
                nowUtc);

            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);

            var createdDto = await BuildOrderDetailDtoAsync(order.Id, resumedExisting: false, nowUtc, ct);
            return Results.Created($"/api/v1/checkout/orders/{order.Id}", createdDto);
        }
        finally
        {
            CheckoutGate.Release();
        }
    }

    // MVP-07-002: GET /api/v1/checkout/orders/{orderId}
    public async Task<IResult> GetCheckoutOrderAsync(
        Guid orderId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (!userId.HasValue)
            return Results.Unauthorized();

        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null)
            return Problem(StatusCodes.Status404NotFound, "Checkout order not found.");

        var student = await db.StudentProfiles.AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId.Value, ct);
        if (student is null || order.StudentId != student.Id)
            return Results.Forbid();

        var nowUtc = clock.GetUtcNow();
        if (order.Status == OrderStatus.Pending && order.ExpiresAtUtc.HasValue && order.ExpiresAtUtc.Value <= nowUtc)
        {
            await ExpireSingleOrderHoldAsync(order, nowUtc, ct);
        }

        var dto = await BuildOrderDetailDtoAsync(order.Id, resumedExisting: false, nowUtc, ct);
        return dto is null
            ? Problem(StatusCodes.Status404NotFound, "Checkout order not found.")
            : Results.Ok(dto);
    }

    // MVP-07-003: POST /api/v1/payments/{orderId}/initiate
    public async Task<IResult> InitiatePaymentAsync(
        Guid orderId,
        ClaimsPrincipal principal,
        InitiatePaymentRequest? request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var studentCtx = await ResolveActiveStudentAsync(principal, ct);
        if (studentCtx is null)
            return Results.Forbid();

        var idempotencyKey = string.IsNullOrWhiteSpace(request?.IdempotencyKey)
            ? null
            : request!.IdempotencyKey.Trim();
        if (idempotencyKey?.Length > 100)
            return Problem(StatusCodes.Status400BadRequest, "IdempotencyKey cannot exceed 100 characters.");

        await CheckoutGate.WaitAsync(ct);
        try
        {
            var nowUtc = clock.GetUtcNow();
            var order = await db.Orders
                .Include(o => o.Payments)
                .FirstOrDefaultAsync(o => o.Id == orderId, ct);

            if (order is null)
                return Problem(StatusCodes.Status404NotFound, "Order not found.");

            if (order.StudentId != studentCtx.Value.Student.Id)
                return Results.Forbid();

            if (order.Status == OrderStatus.Pending && order.ExpiresAtUtc.HasValue && order.ExpiresAtUtc.Value <= nowUtc)
            {
                await ExpireSingleOrderHoldAsync(order, nowUtc, ct);
                return Problem(StatusCodes.Status409Conflict, "Order seat reservation has expired. Please create a new checkout order.");
            }

            if (order.Status != OrderStatus.Pending)
            {
                return Problem(StatusCodes.Status409Conflict, $"Payment cannot be initiated because order is in '{order.Status}' status.");
            }

            var reservation = await db.BatchSeatReservations
                .FirstOrDefaultAsync(r => r.OrderId == order.Id && r.Status == SeatReservationStatus.Pending, ct);
            if (reservation is null || reservation.ExpiresAtUtc <= nowUtc)
            {
                await ExpireSingleOrderHoldAsync(order, nowUtc, ct);
                return Problem(StatusCodes.Status409Conflict, "No active seat reservation exists for this order.");
            }

            if (!paymentGateway.IsConfigured)
            {
                return Problem(
                    StatusCodes.Status503ServiceUnavailable,
                    paymentGateway.UnconfiguredReason ?? "Payment gateway is not configured.");
            }

            Payment? payment = null;
            if (idempotencyKey is not null)
            {
                payment = order.Payments.FirstOrDefault(p => p.IdempotencyKey == idempotencyKey);
            }
            payment ??= order.Payments
                .Where(p => p.Status == PaymentStatus.Pending)
                .OrderByDescending(p => p.CreatedAtUtc)
                .FirstOrDefault();

            if (payment is null)
            {
                var paymentId = Guid.NewGuid();
                payment = new Payment
                {
                    Id = paymentId,
                    OrderId = order.Id,
                    ProviderName = paymentGateway.ProviderName,
                    ProviderTransactionId = $"INIT-{paymentId:N}",
                    Amount = order.Amount,
                    CurrencyCode = order.CurrencyCode,
                    Status = PaymentStatus.Pending,
                    IdempotencyKey = idempotencyKey,
                    CreatedAtUtc = nowUtc
                };
                db.Payments.Add(payment);
            }

            var (firstName, lastName) = SplitFullName(studentCtx.Value.User.FullName);
            var itemTitle = !string.IsNullOrWhiteSpace(order.ClassTitleSnapshot)
                ? $"{order.ClassTitleSnapshot} ({order.BatchNameSnapshot ?? "Batch"})"
                : "UR GURU Class Enrollment";

            var session = paymentGateway.CreateHostedCheckoutSession(new PaymentInitiationRequest(
                OrderId: order.Id.ToString("D"),
                Amount: order.Amount,
                Currency: order.CurrencyCode,
                ItemTitle: itemTitle,
                CustomerFirstName: firstName,
                CustomerLastName: lastName,
                CustomerEmail: studentCtx.Value.User.Email ?? "student@urguru.lk",
                CustomerPhone: !string.IsNullOrWhiteSpace(request?.CustomerPhone)
                    ? request!.CustomerPhone.Trim()
                    : (studentCtx.Value.User.PhoneNumber ?? "0770000000"),
                CustomerAddress: !string.IsNullOrWhiteSpace(studentCtx.Value.Student.School)
                    ? studentCtx.Value.Student.School
                    : "Sri Lanka",
                CustomerCity: !string.IsNullOrWhiteSpace(request?.CustomerCity)
                    ? request!.CustomerCity.Trim()
                    : (!string.IsNullOrWhiteSpace(studentCtx.Value.Student.District)
                        ? studentCtx.Value.Student.District
                        : "Colombo"),
                CustomerCountry: "Sri Lanka",
                CustomField1: payment.Id.ToString("D")));

            if (!session.Succeeded || session.CheckoutUrl is null || session.FormFields is null)
            {
                return Problem(StatusCodes.Status503ServiceUnavailable, session.Error ?? "Could not initialize hosted checkout.");
            }

            AddAudit(
                studentCtx.Value.User.Id,
                "PaymentCheckoutInitiated",
                "Payment",
                payment.Id.ToString(),
                $"Initiated {paymentGateway.ProviderName} {(session.IsSandbox ? "Sandbox" : "Live")} checkout for order {order.Id}.",
                null,
                new { PaymentId = payment.Id, OrderId = order.Id, order.Amount, order.CurrencyCode, session.IsSandbox },
                httpContext.TraceIdentifier,
                nowUtc);

            await db.SaveChangesAsync(ct);

            return Results.Ok(new PaymentInitiationResponse(
                PaymentId: payment.Id,
                OrderId: order.Id,
                ProviderName: paymentGateway.ProviderName,
                IsSandbox: session.IsSandbox,
                CheckoutUrl: session.CheckoutUrl,
                HttpMethod: "POST",
                FormFields: session.FormFields,
                Amount: order.Amount,
                CurrencyCode: order.CurrencyCode,
                ReservationExpiresAtUtc: reservation.ExpiresAtUtc));
        }
        finally
        {
            CheckoutGate.Release();
        }
    }

    // MVP-07-004: POST /api/v1/payments/gateway/webhook
    public async Task<IResult> ProcessGatewayWebhookAsync(
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (httpContext.Request.ContentLength is > 65536)
            return Problem(StatusCodes.Status400BadRequest, "Webhook payload exceeds maximum allowed size.");

        if (!httpContext.Request.HasFormContentType)
            return Problem(StatusCodes.Status400BadRequest, "PayHere webhook requires application/x-www-form-urlencoded content.");

        if (!paymentGateway.IsConfigured)
            return Problem(StatusCodes.Status503ServiceUnavailable, paymentGateway.UnconfiguredReason ?? "Payment gateway is not configured.");

        IFormCollection form;
        try
        {
            form = await httpContext.Request.ReadFormAsync(ct);
        }
        catch (Exception)
        {
            return Problem(StatusCodes.Status400BadRequest, "Invalid form-encoded webhook body.");
        }

        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in form)
        {
            fields[kv.Key] = kv.Value.ToString();
        }

        var verification = paymentGateway.VerifyAndParseNotification(fields);
        var nowUtc = clock.GetUtcNow();

        if (!verification.IsAuthentic || verification.Payload is null)
        {
            logger.LogWarning("Rejected unverified payment gateway webhook: {Reason}", verification.Error);
            AddAudit(
                null,
                "PaymentWebhookRejected",
                "PaymentWebhook",
                fields.GetValueOrDefault("order_id") ?? "unknown",
                $"Rejected unauthenticated gateway webhook: {verification.Error}",
                null,
                new
                {
                    OrderId = fields.GetValueOrDefault("order_id"),
                    PaymentId = fields.GetValueOrDefault("payment_id"),
                    StatusCode = fields.GetValueOrDefault("status_code"),
                    Error = verification.Error
                },
                httpContext.TraceIdentifier,
                nowUtc);
            await db.SaveChangesAsync(ct);
            return Problem(StatusCodes.Status400BadRequest, "Invalid payment notification signature or merchant.");
        }

        var payload = verification.Payload;

        await CheckoutGate.WaitAsync(ct);
        try
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
                : null;

            var existingEvent = await db.PaymentEvents.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ProviderName == paymentGateway.ProviderName &&
                                          e.ProviderEventId == payload.ProviderEventKey, ct);

            if (existingEvent is not null &&
                existingEvent.ProcessingStatus is PaymentEventProcessingStatus.Processed or PaymentEventProcessingStatus.Ignored)
            {
                var dupOrder = Guid.TryParse(payload.OrderId, out var parsedDupOid)
                    ? await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == parsedDupOid, ct)
                    : null;
                var dupPayment = existingEvent.PaymentId.HasValue
                    ? await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == existingEvent.PaymentId.Value, ct)
                    : null;

                if (tx is not null) await tx.CommitAsync(ct);
                return Results.Ok(new PaymentWebhookAckResponse(
                    Received: true,
                    Duplicate: true,
                    OrderId: dupOrder?.Id ?? Guid.Empty,
                    PaymentId: dupPayment?.Id ?? Guid.Empty,
                    OrderStatus: dupOrder?.Status.ToString() ?? "Unknown",
                    PaymentStatus: dupPayment?.Status.ToString() ?? "Unknown"));
            }

            if (!Guid.TryParse(payload.OrderId, out var orderId))
            {
                db.PaymentEvents.Add(new PaymentEvent
                {
                    Id = Guid.NewGuid(),
                    ProviderName = paymentGateway.ProviderName,
                    ProviderEventId = payload.ProviderEventKey,
                    EventType = $"Status:{payload.StatusCode}",
                    ProviderStatusCode = payload.StatusCode,
                    DiagnosticMessage = "Malformed order_id GUID",
                    ReceivedAtUtc = nowUtc,
                    ProcessedAtUtc = nowUtc,
                    ProcessingStatus = PaymentEventProcessingStatus.Failed
                });
                await db.SaveChangesAsync(ct);
                if (tx is not null) await tx.CommitAsync(ct);
                return Problem(StatusCodes.Status400BadRequest, "Notification order_id is invalid.");
            }

            var order = await db.Orders
                .Include(o => o.PricingPolicy)
                .Include(o => o.Payments)
                .FirstOrDefaultAsync(o => o.Id == orderId, ct);

            if (order is null)
            {
                db.PaymentEvents.Add(new PaymentEvent
                {
                    Id = Guid.NewGuid(),
                    OrderId = orderId,
                    ProviderName = paymentGateway.ProviderName,
                    ProviderEventId = payload.ProviderEventKey,
                    EventType = $"Status:{payload.StatusCode}",
                    ProviderStatusCode = payload.StatusCode,
                    DiagnosticMessage = "Order not found",
                    ReceivedAtUtc = nowUtc,
                    ProcessedAtUtc = nowUtc,
                    ProcessingStatus = PaymentEventProcessingStatus.Failed
                });
                await db.SaveChangesAsync(ct);
                if (tx is not null) await tx.CommitAsync(ct);
                return Problem(StatusCodes.Status400BadRequest, "Order referenced by payment notification does not exist.");
            }

            if (payload.Amount != order.Amount ||
                !string.Equals(payload.Currency, order.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            {
                db.PaymentEvents.Add(new PaymentEvent
                {
                    Id = Guid.NewGuid(),
                    OrderId = order.Id,
                    ProviderName = paymentGateway.ProviderName,
                    ProviderEventId = payload.ProviderEventKey,
                    EventType = $"Status:{payload.StatusCode}",
                    ProviderStatusCode = payload.StatusCode,
                    DiagnosticMessage = $"Mismatch: notified {payload.Currency} {payload.Amount:0.00} vs expected {order.CurrencyCode} {order.Amount:0.00}",
                    ReceivedAtUtc = nowUtc,
                    ProcessedAtUtc = nowUtc,
                    ProcessingStatus = PaymentEventProcessingStatus.Failed
                });
                AddAudit(
                    null,
                    "PaymentWebhookMismatch",
                    "Order",
                    order.Id.ToString(),
                    "Rejected PayHere webhook due to amount or currency mismatch.",
                    new { order.Amount, order.CurrencyCode },
                    new { NotifiedAmount = payload.Amount, NotifiedCurrency = payload.Currency, payload.ProviderPaymentId },
                    httpContext.TraceIdentifier,
                    nowUtc);
                await db.SaveChangesAsync(ct);
                if (tx is not null) await tx.CommitAsync(ct);
                return Problem(StatusCodes.Status400BadRequest, "Notification amount or currency does not match the stored order.");
            }

            var payment = ResolveOrAttachPaymentAttempt(order, payload, nowUtc);
            var eventRecord = new PaymentEvent
            {
                Id = Guid.NewGuid(),
                PaymentId = payment.Id,
                OrderId = order.Id,
                ProviderName = paymentGateway.ProviderName,
                ProviderEventId = payload.ProviderEventKey,
                EventType = payload.Outcome.ToString(),
                ProviderStatusCode = payload.StatusCode,
                DiagnosticMessage = payload.StatusMessage,
                ReceivedAtUtc = nowUtc,
                ProcessedAtUtc = nowUtc,
                ProcessingStatus = PaymentEventProcessingStatus.Processed
            };
            db.PaymentEvents.Add(eventRecord);

            var duplicateSemantic = false;

            switch (payload.Outcome)
            {
                case PaymentNotificationOutcome.Success:
                    duplicateSemantic = await ApplySuccessOutcomeAsync(order, payment, payload, httpContext.TraceIdentifier, nowUtc, ct);
                    if (duplicateSemantic) eventRecord.ProcessingStatus = PaymentEventProcessingStatus.Ignored;
                    break;

                case PaymentNotificationOutcome.Pending:
                    if (payment.Status == PaymentStatus.Pending)
                    {
                        payment.UpdatedAtUtc = nowUtc;
                    }
                    else
                    {
                        eventRecord.ProcessingStatus = PaymentEventProcessingStatus.Ignored;
                        duplicateSemantic = true;
                    }
                    break;

                case PaymentNotificationOutcome.Cancelled:
                    await ApplyCancelledOutcomeAsync(order, payment, httpContext.TraceIdentifier, nowUtc, ct);
                    break;

                case PaymentNotificationOutcome.Failed:
                    await ApplyFailedOutcomeAsync(order, payment, httpContext.TraceIdentifier, nowUtc, ct);
                    break;

                case PaymentNotificationOutcome.Chargedback:
                    await ApplyChargebackOutcomeAsync(order, payment, httpContext.TraceIdentifier, nowUtc, ct);
                    break;
            }

            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);

            return Results.Ok(new PaymentWebhookAckResponse(
                Received: true,
                Duplicate: duplicateSemantic,
                OrderId: order.Id,
                PaymentId: payment.Id,
                OrderStatus: order.Status.ToString(),
                PaymentStatus: payment.Status.ToString()));
        }
        finally
        {
            CheckoutGate.Release();
        }
    }

    // MVP-07-005: GET /api/v1/payments/{paymentId}/status
    public async Task<IResult> GetPaymentStatusAsync(
        Guid paymentId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (!userId.HasValue) return Results.Unauthorized();

        var payment = await db.Payments
            .Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct);

        if (payment is null)
            return Problem(StatusCodes.Status404NotFound, "Payment not found.");

        var isAdmin = principal.IsInRole(UserRoles.Admin);
        if (!isAdmin)
        {
            var student = await db.StudentProfiles.AsNoTracking()
                .FirstOrDefaultAsync(s => s.UserId == userId.Value, ct);
            if (student is null || payment.Order.StudentId != student.Id)
                return Results.Forbid();
        }

        var nowUtc = clock.GetUtcNow();
        if (payment.Status == PaymentStatus.Pending &&
            payment.Order.Status == OrderStatus.Pending &&
            payment.Order.ExpiresAtUtc.HasValue &&
            payment.Order.ExpiresAtUtc.Value <= nowUtc)
        {
            await ExpireSingleOrderHoldAsync(payment.Order, nowUtc, ct);
        }

        return Results.Ok(await BuildPaymentStatusDtoAsync(payment, ct));
    }

    // Development-only local payment simulator: POST /api/v1/payments/{orderId}/simulate
    public async Task<IResult> SimulateLocalPaymentAsync(
        Guid orderId,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!IsLocalSimulationAvailable())
            return Results.NotFound();

        var studentCtx = await ResolveActiveStudentAsync(principal, ct);
        if (studentCtx is null)
            return Results.Forbid();

        await CheckoutGate.WaitAsync(ct);
        try
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
                : null;

            var nowUtc = clock.GetUtcNow();
            var order = await db.Orders
                .Include(o => o.Payments)
                .Include(o => o.PricingPolicy)
                .FirstOrDefaultAsync(o => o.Id == orderId, ct);

            if (order is null)
                return Problem(StatusCodes.Status404NotFound, "Order not found.");

            if (order.StudentId != studentCtx.Value.Student.Id)
                return Results.Forbid();

            var completedPayment = order.Payments
                .Where(p => p.Status == PaymentStatus.Completed)
                .OrderByDescending(p => p.VerifiedAtUtc ?? p.CreatedAtUtc)
                .FirstOrDefault();

            if (order.Status == OrderStatus.Paid && completedPayment is not null)
            {
                if (tx is not null) await tx.CommitAsync(ct);
                return Results.Ok(await BuildPaymentStatusDtoAsync(completedPayment, ct));
            }

            if (order.Status == OrderStatus.Pending && order.ExpiresAtUtc.HasValue && order.ExpiresAtUtc.Value <= nowUtc)
            {
                await ExpireSingleOrderHoldAsync(order, nowUtc, ct);
                if (tx is not null) await tx.CommitAsync(ct);
                return Problem(
                    StatusCodes.Status409Conflict,
                    "Order seat reservation has expired. Please reserve a new seat and start checkout again.");
            }

            if (order.Status != OrderStatus.Pending)
            {
                return Problem(
                    StatusCodes.Status409Conflict,
                    $"Payment cannot be simulated because order is in '{order.Status}' status.");
            }

            var reservation = await db.BatchSeatReservations
                .FirstOrDefaultAsync(r => r.OrderId == order.Id && r.Status == SeatReservationStatus.Pending, ct);
            if (reservation is null || reservation.ExpiresAtUtc <= nowUtc)
            {
                await ExpireSingleOrderHoldAsync(order, nowUtc, ct);
                if (tx is not null) await tx.CommitAsync(ct);
                return Problem(
                    StatusCodes.Status409Conflict,
                    "No active seat reservation exists for this order. Please reserve a new seat and try again.");
            }

            var demoTxId = $"DEMO-{nowUtc:yyyyMMdd}-{order.Id.ToString("N")[..6].ToUpperInvariant()}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
            var payment = order.Payments
                .Where(p => p.Status == PaymentStatus.Pending && p.ProviderName == LocalDemoProviderName)
                .OrderByDescending(p => p.CreatedAtUtc)
                .FirstOrDefault();

            if (payment is null)
            {
                payment = new Payment
                {
                    Id = Guid.NewGuid(),
                    OrderId = order.Id,
                    ProviderName = LocalDemoProviderName,
                    ProviderTransactionId = demoTxId,
                    ProviderMethod = "SimulatedCard",
                    Amount = order.Amount,
                    CurrencyCode = order.CurrencyCode,
                    Status = PaymentStatus.Pending,
                    LastProviderStatusCode = 2,
                    StatusMessage = "Simulated local demo payment (no money charged)",
                    IdempotencyKey = $"sim-{order.Id:N}",
                    CreatedAtUtc = nowUtc,
                    UpdatedAtUtc = nowUtc
                };
                db.Payments.Add(payment);
                order.Payments.Add(payment);
            }
            else
            {
                payment.ProviderTransactionId = demoTxId;
                payment.ProviderMethod = "SimulatedCard";
                payment.LastProviderStatusCode = 2;
                payment.StatusMessage = "Simulated local demo payment (no money charged)";
                payment.UpdatedAtUtc = nowUtc;
            }

            var payload = new PaymentNotificationPayload(
                MerchantId: LocalDemoProviderName,
                OrderId: order.Id.ToString("D"),
                ProviderPaymentId: demoTxId,
                Amount: order.Amount,
                AmountRaw: order.Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                Currency: order.CurrencyCode,
                StatusCode: 2,
                Outcome: PaymentNotificationOutcome.Success,
                Method: "SimulatedCard",
                StatusMessage: "Simulated local demo payment (no money charged)",
                CustomField1: payment.Id.ToString("D"),
                CustomField2: order.StudentId.ToString("D"),
                ProviderEventKey: $"sim-evt-{payment.Id:N}-{Guid.NewGuid():N}");

            await ApplySuccessOutcomeAsync(order, payment, payload, httpContext.TraceIdentifier, nowUtc, ct);
            var activated = order.Status == OrderStatus.Paid && payment.Status == PaymentStatus.Completed;

            db.PaymentEvents.Add(new PaymentEvent
            {
                Id = Guid.NewGuid(),
                PaymentId = payment.Id,
                OrderId = order.Id,
                ProviderName = LocalDemoProviderName,
                ProviderEventId = payload.ProviderEventKey,
                EventType = "SimulatedSuccess",
                ProviderStatusCode = 2,
                DiagnosticMessage = "Local development payment simulation (no money charged)",
                ReceivedAtUtc = nowUtc,
                ProcessedAtUtc = nowUtc,
                ProcessingStatus = activated ? PaymentEventProcessingStatus.Processed : PaymentEventProcessingStatus.Failed
            });

            AddAudit(
                studentCtx.Value.User.Id,
                "LocalDemoPaymentSimulated",
                "Order",
                order.Id.ToString(),
                "Completed Development-only simulated student checkout payment.",
                null,
                new { OrderId = order.Id, PaymentId = payment.Id, DemoTxId = demoTxId, payment.Amount, payment.CurrencyCode, Activated = activated },
                httpContext.TraceIdentifier,
                nowUtc);

            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);

            if (!activated)
            {
                return Problem(
                    StatusCodes.Status409Conflict,
                    order.ReconciliationReason ?? "Batch is no longer eligible for enrollment.");
            }

            return Results.Ok(await BuildPaymentStatusDtoAsync(payment, ct));
        }
        finally
        {
            CheckoutGate.Release();
        }
    }

    private async Task<PaymentStatusResponse> BuildPaymentStatusDtoAsync(Payment payment, CancellationToken ct)
    {
        var batchInfo = await (
            from b in db.ClassBatches.AsNoTracking()
            join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
            where b.Id == payment.Order.BatchId
            select new { b.Id, ClassOfferingId = c.Id, c.Title, b.BatchName }
        ).FirstOrDefaultAsync(ct);

        var enrollment = await db.Enrollments.AsNoTracking()
            .FirstOrDefaultAsync(e => e.BatchId == payment.Order.BatchId &&
                                      e.StudentId == payment.Order.StudentId &&
                                      e.Status == EnrollmentStatus.Active, ct);

        return new PaymentStatusResponse(
            PaymentId: payment.Id,
            OrderId: payment.OrderId,
            BatchId: payment.Order.BatchId,
            ClassOfferingId: batchInfo?.ClassOfferingId ?? Guid.Empty,
            ClassTitle: payment.Order.ClassTitleSnapshot ?? batchInfo?.Title ?? "Class",
            BatchName: payment.Order.BatchNameSnapshot ?? batchInfo?.BatchName ?? "Batch",
            ProviderName: payment.ProviderName,
            ProviderTransactionId: payment.ProviderTransactionId,
            ProviderMethod: payment.ProviderMethod,
            Amount: payment.Amount,
            CurrencyCode: payment.CurrencyCode,
            PaymentStatus: payment.Status.ToString(),
            OrderStatus: payment.Order.Status.ToString(),
            EnrollmentActive: enrollment is not null,
            EnrollmentId: enrollment?.Id,
            ReconciliationRequired: payment.Status == PaymentStatus.ReconciliationRequired ||
                                    payment.Order.Status == OrderStatus.ReconciliationRequired,
            ReconciliationReason: payment.Order.ReconciliationReason,
            StatusMessage: payment.StatusMessage,
            CreatedAtUtc: payment.CreatedAtUtc,
            VerifiedAtUtc: payment.VerifiedAtUtc,
            ReservationExpiresAtUtc: payment.Order.ExpiresAtUtc,
            IsSimulated: string.Equals(payment.ProviderName, LocalDemoProviderName, StringComparison.OrdinalIgnoreCase));
    }

    internal bool IsLocalSimulationAvailable()
    {
        if (hostEnvironment?.IsDevelopment() != true) return false;
        var sim = simulationOptions?.Value;
        if (sim is null || !sim.Enabled || sim.AllowedDatabaseNames.Length == 0) return false;

        var connStr = configuration?.GetConnectionString("SqlServer");
        if (string.IsNullOrWhiteSpace(connStr)) return false;

        try
        {
            var builder = new SqlConnectionStringBuilder(connStr);
            if (!IsLocalSqlServerHost(builder.DataSource)) return false;
            var dbName = builder.InitialCatalog?.Trim();
            if (string.IsNullOrWhiteSpace(dbName)) return false;
            return sim.AllowedDatabaseNames.Any(allowed =>
                !string.IsNullOrWhiteSpace(allowed) &&
                string.Equals(allowed.Trim(), dbName, StringComparison.OrdinalIgnoreCase));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsLocalSqlServerHost(string? dataSource)
    {
        if (string.IsNullOrWhiteSpace(dataSource)) return false;
        var normalized = dataSource.Trim();
        if (normalized.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[4..].Trim();
        var hostPart = normalized.Split(',')[0].Split('\\')[0].Trim();
        return hostPart.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
               hostPart.Equals(".", StringComparison.Ordinal) ||
               hostPart.Equals("127.0.0.1", StringComparison.Ordinal) ||
               hostPart.Equals("::1", StringComparison.Ordinal) ||
               hostPart.Equals("(local)", StringComparison.OrdinalIgnoreCase) ||
               hostPart.Equals("(localdb)", StringComparison.OrdinalIgnoreCase) ||
               hostPart.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }

    // MVP-07-006: GET /api/v1/students/me/payments
    public async Task<IResult> ListMyPaymentsAsync(
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        string? status,
        CancellationToken ct)
    {
        var studentCtx = await ResolveActiveStudentAsync(principal, ct);
        if (studentCtx is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50)
            return Problem(StatusCodes.Status400BadRequest, "Page must be >= 1 and pageSize between 1 and 50.");

        OrderStatus? filterStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<OrderStatus>(status.Trim(), true, out var parsed))
                return Problem(StatusCodes.Status400BadRequest, $"Unsupported order status filter '{status}'.");
            filterStatus = parsed;
        }

        var nowUtc = clock.GetUtcNow();
        var staleOrders = await db.Orders
            .Where(o => o.StudentId == studentCtx.Value.Student.Id &&
                        o.Status == OrderStatus.Pending &&
                        o.ExpiresAtUtc != null &&
                        o.ExpiresAtUtc <= nowUtc)
            .ToListAsync(ct);
        foreach (var stale in staleOrders)
        {
            await ExpireSingleOrderHoldAsync(stale, nowUtc, ct);
        }

        var baseQuery = db.Orders.AsNoTracking()
            .Where(o => o.StudentId == studentCtx.Value.Student.Id);
        if (filterStatus.HasValue)
            baseQuery = baseQuery.Where(o => o.Status == filterStatus.Value);

        var totalCount = await baseQuery.CountAsync(ct);
        var orders = await baseQuery
            .Include(o => o.Payments)
            .Include(o => o.Refunds)
            .OrderByDescending(o => o.CreatedAtUtc)
            .ThenBy(o => o.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .ToListAsync(ct);

        var batchIds = orders.Select(o => o.BatchId).Distinct().ToList();
        var batchLookup = await (
            from b in db.ClassBatches.AsNoTracking()
            join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
            where batchIds.Contains(b.Id)
            select new { b.Id, ClassOfferingId = c.Id, c.Title, b.BatchName }
        ).ToDictionaryAsync(x => x.Id, ct);

        var activeEnrollmentBatches = (await db.Enrollments.AsNoTracking()
            .Where(e => e.StudentId == studentCtx.Value.Student.Id &&
                        batchIds.Contains(e.BatchId) &&
                        e.Status == EnrollmentStatus.Active)
            .Select(e => e.BatchId)
            .ToListAsync(ct)).ToHashSet();

        var items = orders.Select(o =>
        {
            var latestPayment = o.Payments
                .OrderByDescending(pay => pay.Status == PaymentStatus.Completed || pay.Status == PaymentStatus.Refunded ? 1 : 0)
                .ThenByDescending(pay => pay.CreatedAtUtc)
                .FirstOrDefault();

            var activeRefund = o.Refunds
                .Where(r => r.Status is RefundStatus.Requested or RefundStatus.Approved or RefundStatus.Processed)
                .OrderByDescending(r => r.CreatedAtUtc)
                .FirstOrDefault();

            batchLookup.TryGetValue(o.BatchId, out var bInfo);

            var canRefund = o.Status == OrderStatus.Paid &&
                            latestPayment?.Status == PaymentStatus.Completed &&
                            activeRefund is null;

            return new StudentPaymentHistoryItemDto(
                OrderId: o.Id,
                PaymentId: latestPayment?.Id,
                ClassOfferingId: bInfo?.ClassOfferingId ?? Guid.Empty,
                ClassTitle: o.ClassTitleSnapshot ?? bInfo?.Title ?? "Class",
                BatchId: o.BatchId,
                BatchName: o.BatchNameSnapshot ?? bInfo?.BatchName ?? "Batch",
                Amount: o.Amount,
                CurrencyCode: o.CurrencyCode,
                OrderStatus: o.Status.ToString(),
                PaymentStatus: latestPayment?.Status.ToString(),
                ProviderName: latestPayment?.ProviderName,
                ProviderTransactionId: latestPayment?.ProviderTransactionId,
                EnrollmentActive: activeEnrollmentBatches.Contains(o.BatchId),
                ReceiptAvailable: latestPayment?.Status is PaymentStatus.Completed or PaymentStatus.Refunded,
                CanRequestRefund: canRefund,
                ActiveRefundStatus: activeRefund?.Status.ToString(),
                CreatedAtUtc: o.CreatedAtUtc,
                PaidAtUtc: o.PaidAtUtc ?? latestPayment?.VerifiedAtUtc,
                ReservationExpiresAtUtc: o.ExpiresAtUtc);
        }).ToList();

        return Results.Ok(ToPagedResult(items, p, ps, totalCount));
    }

    // MVP-07-007: GET /api/v1/payments/{paymentId}/receipt
    public async Task<IResult> GetPaymentReceiptAsync(
        Guid paymentId,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (!userId.HasValue) return Results.Unauthorized();

        var payment = await db.Payments.AsNoTracking()
            .Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct);

        if (payment is null)
            return Problem(StatusCodes.Status404NotFound, "Payment not found.");

        var studentRow = await (
            from sp in db.StudentProfiles.AsNoTracking()
            join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
            where sp.Id == payment.Order.StudentId
            select new { sp, u }
        ).FirstOrDefaultAsync(ct);

        var isAdmin = principal.IsInRole(UserRoles.Admin);
        if (!isAdmin && (studentRow is null || studentRow.u.Id != userId.Value))
            return Results.Forbid();

        if (payment.Status is not (PaymentStatus.Completed or PaymentStatus.Refunded))
        {
            return Problem(
                StatusCodes.Status409Conflict,
                $"Receipt is only available for completed or refunded payments (current status: {payment.Status}).");
        }

        var batchInfo = await (
            from b in db.ClassBatches.AsNoTracking()
            join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
            where b.Id == payment.Order.BatchId
            select new { b.Id, ClassOfferingId = c.Id, c.Title, b.BatchName, b.StartsOn, b.EndsOn }
        ).FirstOrDefaultAsync(ct);

        var subtotal = payment.Order.SubtotalAmount > 0m ? payment.Order.SubtotalAmount : payment.Order.Amount;
        var paidAt = payment.VerifiedAtUtc ?? payment.Order.PaidAtUtc ?? payment.CreatedAtUtc;
        var receiptNo = $"URG-RCP-{paidAt:yyyyMMdd}-{payment.Id.ToString("N")[..8].ToUpperInvariant()}";

        return Results.Ok(new PaymentReceiptResponse(
            ReceiptNumber: receiptNo,
            PaymentId: payment.Id,
            OrderId: payment.OrderId,
            ProviderName: payment.ProviderName,
            ProviderTransactionId: payment.ProviderTransactionId,
            ProviderMethod: payment.ProviderMethod,
            StudentName: studentRow?.u.FullName ?? "Student",
            StudentEmail: studentRow?.u.Email ?? string.Empty,
            ClassOfferingId: batchInfo?.ClassOfferingId ?? Guid.Empty,
            ClassTitle: payment.Order.ClassTitleSnapshot ?? batchInfo?.Title ?? "Class",
            BatchId: payment.Order.BatchId,
            BatchName: payment.Order.BatchNameSnapshot ?? batchInfo?.BatchName ?? "Batch",
            AccessStartsOn: payment.Order.AccessStartsOnSnapshot ?? batchInfo?.StartsOn,
            AccessEndsOn: payment.Order.AccessEndsOnSnapshot ?? batchInfo?.EndsOn,
            BillableHours: payment.Order.BillableHoursSnapshot,
            HourlyRate: payment.Order.HourlyRateSnapshot,
            SubtotalAmount: subtotal,
            PlatformFeeAmount: payment.Order.PlatformFeeAmount,
            TaxAmount: payment.Order.TaxAmount,
            TotalAmount: payment.Amount,
            CurrencyCode: payment.CurrencyCode,
            PaymentStatus: payment.Status.ToString(),
            OrderStatus: payment.Order.Status.ToString(),
            PaidAtUtc: paidAt,
            IssuedAtUtc: clock.GetUtcNow(),
            IsSimulated: string.Equals(payment.ProviderName, LocalDemoProviderName, StringComparison.OrdinalIgnoreCase)));
    }

    // MVP-07-008: POST /api/v1/refunds
    public async Task<IResult> CreateStudentRefundAsync(
        ClaimsPrincipal principal,
        CreateStudentRefundRequest request,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var studentCtx = await ResolveActiveStudentAsync(principal, ct);
        if (studentCtx is null)
            return Results.Forbid();

        if (request.PaymentId == Guid.Empty)
            return Problem(StatusCodes.Status400BadRequest, "PaymentId is required.");

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length is < 5 or > 500)
            return Problem(StatusCodes.Status400BadRequest, "Reason must be between 5 and 500 characters.");

        await CheckoutGate.WaitAsync(ct);
        try
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
                : null;

            var payment = await db.Payments
                .Include(p => p.Order)
                .FirstOrDefaultAsync(p => p.Id == request.PaymentId, ct);

            if (payment is null)
                return Problem(StatusCodes.Status404NotFound, "Payment not found.");

            if (payment.Order.StudentId != studentCtx.Value.Student.Id)
                return Results.Forbid();

            if (payment.Status != PaymentStatus.Completed || payment.Order.Status != OrderStatus.Paid)
            {
                return Problem(
                    StatusCodes.Status409Conflict,
                    "Manual refunds can only be requested against a Paid order with a Completed payment.");
            }

            if (request.Amount.HasValue && request.Amount.Value != payment.Amount)
            {
                return Problem(
                    StatusCodes.Status422UnprocessableEntity,
                    "Partial refunds are not supported pending policy sign-off (OD-04); refund amount must equal the full payment amount.");
            }

            var duplicateExists = await db.Refunds.AsNoTracking()
                .AnyAsync(r => r.PaymentId == payment.Id &&
                               (r.Status == RefundStatus.Requested ||
                                r.Status == RefundStatus.Approved ||
                                r.Status == RefundStatus.Processed), ct);

            if (duplicateExists)
            {
                return Problem(
                    StatusCodes.Status409Conflict,
                    "An active or completed refund request already exists for this payment.");
            }

            var nowUtc = clock.GetUtcNow();
            var refund = new Refund
            {
                Id = Guid.NewGuid(),
                OrderId = payment.OrderId,
                PaymentId = payment.Id,
                RequestedByUserId = studentCtx.Value.User.Id,
                Reason = reason,
                Amount = payment.Amount,
                CurrencyCode = payment.CurrencyCode,
                Status = RefundStatus.Requested,
                CreatedAtUtc = nowUtc
            };
            db.Refunds.Add(refund);

            AddAudit(
                studentCtx.Value.User.Id,
                "StudentRefundRequested",
                "Refund",
                refund.Id.ToString(),
                $"Student requested manual refund for payment {payment.Id} ({payment.CurrencyCode} {payment.Amount:0.00}).",
                null,
                new { refund.Id, refund.OrderId, refund.PaymentId, refund.Amount, refund.CurrencyCode, Status = nameof(RefundStatus.Requested) },
                httpContext.TraceIdentifier,
                nowUtc);

            await NotifyAdminsAsync(
                "RefundRequested",
                "New manual refund request",
                $"A student submitted a manual refund request ({payment.CurrencyCode} {payment.Amount:0.00}) for order {payment.OrderId}.",
                "Refund",
                refund.Id,
                nowUtc,
                ct);

            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);

            var dto = await BuildStudentRefundDtoAsync(refund, payment.Order, ct);
            return Results.Created($"/api/v1/students/me/refunds", dto);
        }
        finally
        {
            CheckoutGate.Release();
        }
    }

    // MVP-07-009: GET /api/v1/students/me/refunds
    public async Task<IResult> ListMyRefundsAsync(
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        string? status,
        CancellationToken ct)
    {
        var studentCtx = await ResolveActiveStudentAsync(principal, ct);
        if (studentCtx is null)
            return Problem(StatusCodes.Status404NotFound, "Student profile not found.");

        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50)
            return Problem(StatusCodes.Status400BadRequest, "Page must be >= 1 and pageSize between 1 and 50.");

        RefundStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<RefundStatus>(status.Trim(), true, out var parsed))
                return Problem(StatusCodes.Status400BadRequest, $"Unsupported refund status filter '{status}'.");
            statusFilter = parsed;
        }

        var query = db.Refunds.AsNoTracking()
            .Include(r => r.Order)
            .Where(r => r.Order.StudentId == studentCtx.Value.Student.Id);

        if (statusFilter.HasValue)
            query = query.Where(r => r.Status == statusFilter.Value);

        var totalCount = await query.CountAsync(ct);
        var refunds = await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenBy(r => r.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .ToListAsync(ct);

        var items = new List<StudentRefundItemResponse>(refunds.Count);
        foreach (var r in refunds)
        {
            items.Add(await BuildStudentRefundDtoAsync(r, r.Order, ct));
        }

        return Results.Ok(ToPagedResult(items, p, ps, totalCount));
    }

    // MVP-07-010: GET /api/v1/teacher/me/earnings
    public async Task<IResult> GetMyTeacherEarningsAsync(
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var teacherCtx = await ResolveActiveTeacherAsync(principal, ct);
        if (teacherCtx is null)
            return Problem(StatusCodes.Status404NotFound, "Teacher profile not found.");

        var teacherId = teacherCtx.Value.Teacher.Id;
        var nowUtc = clock.GetUtcNow();

        var teacherBatches = await (
            from b in db.ClassBatches.AsNoTracking()
            join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
            where c.TeacherProfileId == teacherId
            select new { b.Id, c.Title, b.BatchName }
        ).ToListAsync(ct);

        var batchMap = teacherBatches.ToDictionary(x => x.Id);
        var batchIds = batchMap.Keys.ToList();

        var activePaidEnrollmentsCount = await db.Enrollments.AsNoTracking()
            .CountAsync(e => batchIds.Contains(e.BatchId) &&
                             e.Status == EnrollmentStatus.Active &&
                             e.OrderId != null, ct);

        var verifiedTuitionGmv = await db.Orders.AsNoTracking()
            .Where(o => batchIds.Contains(o.BatchId) && o.Status == OrderStatus.Paid)
            .SumAsync(o => (decimal?)o.Amount, ct) ?? 0m;

        var activePolicy = await db.PricingPolicies.AsNoTracking()
            .Where(p => p.IsActive &&
                        p.EffectiveFromUtc <= nowUtc &&
                        (p.EffectiveToUtc == null || p.EffectiveToUtc > nowUtc))
            .OrderByDescending(p => p.EffectiveFromUtc)
            .FirstOrDefaultAsync(ct);

        var commissionPolicyConfigured = Policy.CommissionPolicyApproved && activePolicy is not null;

        var earnings = await db.TeacherEarnings.AsNoTracking()
            .Where(e => e.TeacherProfileId == teacherId)
            .OrderByDescending(e => e.CalculatedAtUtc)
            .ToListAsync(ct);

        var heldOrderIds = (await db.Refunds.AsNoTracking()
            .Where(r => r.Status == RefundStatus.Requested ||
                        r.Status == RefundStatus.Approved ||
                        r.Status == RefundStatus.Processed)
            .Select(r => r.OrderId)
            .ToListAsync(ct)).ToHashSet();

        var payouts = await db.TeacherPayouts.AsNoTracking()
            .Where(p => p.TeacherProfileId == teacherId)
            .ToListAsync(ct);

        var paidOutTotal = payouts
            .Where(p => p.Status == TeacherPayoutStatus.Processed)
            .Sum(p => p.Amount);

        var pendingInstructionsTotal = payouts
            .Where(p => p.Status is TeacherPayoutStatus.Draft or TeacherPayoutStatus.Approved)
            .Sum(p => p.Amount);

        var hasRecordedEarnings = earnings.Count > 0;
        var canReportFigures = commissionPolicyConfigured || hasRecordedEarnings;

        var nonVoided = earnings.Where(e => e.Status != TeacherEarningStatus.Voided).ToList();
        decimal? recordedGross = canReportFigures ? nonVoided.Sum(e => e.GrossAmount) : null;
        decimal? recordedCommission = canReportFigures ? nonVoided.Sum(e => e.CommissionAmount) : null;
        decimal? accruedNet = canReportFigures
            ? nonVoided.Where(e => e.Status == TeacherEarningStatus.Accrued).Sum(e => e.NetAmount)
            : null;
        decimal? eligibleUnheld = canReportFigures
            ? nonVoided
                .Where(e => e.Status == TeacherEarningStatus.EligibleForPayout &&
                            (!e.OrderId.HasValue || !heldOrderIds.Contains(e.OrderId.Value)))
                .Sum(e => e.NetAmount)
            : null;
        decimal? refundHeld = canReportFigures
            ? nonVoided
                .Where(e => e.OrderId.HasValue && heldOrderIds.Contains(e.OrderId.Value))
                .Sum(e => e.NetAmount)
            : null;
        decimal? availableForInstruction = eligibleUnheld.HasValue
            ? Math.Max(0m, eligibleUnheld.Value - pendingInstructionsTotal)
            : null;

        var missingBatchIds = earnings.Select(e => e.BatchId).Where(id => !batchMap.ContainsKey(id)).Distinct().ToList();
        if (missingBatchIds.Count > 0)
        {
            var extraBatches = await (
                from b in db.ClassBatches.AsNoTracking()
                join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
                where missingBatchIds.Contains(b.Id)
                select new { b.Id, c.Title, b.BatchName }
            ).ToListAsync(ct);
            foreach (var eb in extraBatches) batchMap[eb.Id] = eb;
        }

        var recentDtos = earnings.Take(25).Select(e =>
        {
            batchMap.TryGetValue(e.BatchId, out var bInfo);
            var isHeld = e.OrderId.HasValue && heldOrderIds.Contains(e.OrderId.Value);
            return new TeacherEarningItemDto(
                EarningId: e.Id,
                OrderId: e.OrderId,
                BatchId: e.BatchId,
                ClassTitle: bInfo?.Title ?? "Class",
                BatchName: bInfo?.BatchName ?? "Batch",
                EligibleCompletedHours: e.EligibleCompletedHours,
                GrossAmount: e.GrossAmount,
                CommissionAmount: e.CommissionAmount,
                NetAmount: e.NetAmount,
                Status: e.Status.ToString(),
                HeldByRefundOrDispute: isHeld,
                CalculatedAtUtc: e.CalculatedAtUtc);
        }).ToList();

        var policyNote = commissionPolicyConfigured
            ? "Earnings calculated from verified paid enrollments using the active configured commission policy. Payouts are processed manually by Finance."
            : "Commission, tax, and payout reserve rules are pending stakeholder approval (OD-03 / OD-04). Verified class tuition receipts are tracked as GMV until commission policy is enabled.";

        return Results.Ok(new TeacherEarningsSummaryResponse(
            TeacherProfileId: teacherId,
            CurrencyCode: "LKR",
            CommissionPolicyConfigured: commissionPolicyConfigured,
            ConfiguredCommissionPercentage: commissionPolicyConfigured ? activePolicy!.CommissionPercentage : null,
            PolicyStatusNote: policyNote,
            ActivePaidEnrollmentsCount: activePaidEnrollmentsCount,
            VerifiedTuitionGmv: verifiedTuitionGmv,
            RecordedGrossEarnings: recordedGross,
            RecordedCommissionAmount: recordedCommission,
            AccruedNetEarnings: accruedNet,
            EligibleUnheldNetEarnings: eligibleUnheld,
            RefundHeldNetEarnings: refundHeld,
            PaidOutTotal: paidOutTotal,
            PendingPayoutInstructionsTotal: pendingInstructionsTotal,
            AvailableForPayoutInstruction: availableForInstruction,
            RecentEarnings: recentDtos));
    }

    // MVP-07-011: GET /api/v1/teacher/me/payouts
    public async Task<IResult> ListMyTeacherPayoutsAsync(
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        string? status,
        CancellationToken ct)
    {
        var teacherCtx = await ResolveActiveTeacherAsync(principal, ct);
        if (teacherCtx is null)
            return Problem(StatusCodes.Status404NotFound, "Teacher profile not found.");

        var p = page ?? 1;
        var ps = pageSize ?? 20;
        if (p < 1 || ps < 1 || ps > 50)
            return Problem(StatusCodes.Status400BadRequest, "Page must be >= 1 and pageSize between 1 and 50.");

        var query = db.TeacherPayouts.AsNoTracking()
            .Where(pay => pay.TeacherProfileId == teacherCtx.Value.Teacher.Id);

        if (!string.IsNullOrWhiteSpace(status))
        {
            var trimmed = status.Trim();
            if (string.Equals(trimmed, "InstructionRecorded", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(pay => pay.Status == TeacherPayoutStatus.Approved && pay.ProcessedAtUtc == null);
            }
            else if (Enum.TryParse<TeacherPayoutStatus>(trimmed, true, out var parsed))
            {
                query = query.Where(pay => pay.Status == parsed);
            }
            else
            {
                return Problem(StatusCodes.Status400BadRequest, $"Unsupported payout status filter '{status}'.");
            }
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(pay => pay.CreatedAtUtc)
            .ThenBy(pay => pay.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .Select(pay => new TeacherPayoutHistoryItemDto(
                pay.Id,
                pay.Amount,
                pay.CurrencyCode,
                pay.Status == TeacherPayoutStatus.Approved && pay.ProcessedAtUtc == null
                    ? "InstructionRecorded"
                    : pay.Status.ToString(),
                pay.BankReference,
                pay.Reason,
                pay.CreatedAtUtc,
                pay.ProcessedAtUtc))
            .ToListAsync(ct);

        return Results.Ok(ToPagedResult(items, p, ps, totalCount));
    }

    // MVP-07-012: GET /api/v1/admin/finance/summary
    public async Task<IResult> GetAdminFinanceSummaryAsync(
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminUserIdAsync(principal, ct) is null)
            return Results.Unauthorized();

        var nowUtc = clock.GetUtcNow();
        var payments = await db.Payments.AsNoTracking().ToListAsync(ct);
        var refunds = await db.Refunds.AsNoTracking().ToListAsync(ct);
        var earnings = await db.TeacherEarnings.AsNoTracking().ToListAsync(ct);
        var payouts = await db.TeacherPayouts.AsNoTracking().ToListAsync(ct);
        var ledger = await db.FinancialLedgerEntries.AsNoTracking().ToListAsync(ct);

        // Verified gross receipts collected (Completed + Refunded were originally collected tuition GMV)
        var verifiedPaidOrRefunded = payments
            .Where(p => p.Status is PaymentStatus.Completed or PaymentStatus.Refunded)
            .ToList();
        var gmv = verifiedPaidOrRefunded.Sum(p => p.Amount);

        var completedPayments = payments.Where(p => p.Status == PaymentStatus.Completed).ToList();
        var pendingPaymentsCount = payments.Count(p => p.Status == PaymentStatus.Pending);
        var failedOrCancelledCount = payments.Count(p => p.Status is PaymentStatus.Failed or PaymentStatus.Cancelled);
        var reconPayments = payments.Where(p => p.Status == PaymentStatus.ReconciliationRequired).ToList();
        var chargebacks = payments.Where(p => p.Status == PaymentStatus.Chargedback).ToList();

        var requestedRefunds = refunds.Where(r => r.Status == RefundStatus.Requested).ToList();
        var approvedRefunds = refunds.Where(r => r.Status == RefundStatus.Approved).ToList();
        var processedRefunds = refunds.Where(r => r.Status == RefundStatus.Processed).ToList();
        var processedRefundsTotal = processedRefunds.Sum(r => r.ActualRefundedAmount ?? r.Amount);

        var cashDebits = ledger.Where(l => l.AccountCode == AccountCashClearing).Sum(l => l.DebitAmount);
        var cashCredits = ledger.Where(l => l.AccountCode == AccountCashClearing).Sum(l => l.CreditAmount);
        var netCashFromLedger = cashDebits - cashCredits;
        var netCollected = ledger.Count > 0
            ? netCashFromLedger
            : Math.Max(0m, gmv + reconPayments.Sum(p => p.Amount) - processedRefundsTotal);

        var activePolicy = await db.PricingPolicies.AsNoTracking()
            .Where(p => p.IsActive &&
                        p.EffectiveFromUtc <= nowUtc &&
                        (p.EffectiveToUtc == null || p.EffectiveToUtc > nowUtc))
            .OrderByDescending(p => p.EffectiveFromUtc)
            .FirstOrDefaultAsync(ct);

        var commissionPolicyConfigured = Policy.CommissionPolicyApproved && activePolicy is not null;

        var commissionEntries = ledger.Where(l => l.AccountCode == AccountPlatformCommissionRevenue).ToList();
        var commissionLedgerNet = commissionEntries.Sum(l => l.CreditAmount - l.DebitAmount);
        decimal? recognizedCommissionRevenue = commissionPolicyConfigured || commissionEntries.Count > 0
            ? commissionLedgerNet
            : null;

        var unallocatedCustodialGmv = ledger
            .Where(l => l.AccountCode == AccountTuitionGmvLiability)
            .Sum(l => l.CreditAmount - l.DebitAmount);

        var unallocatedReconLiability = ledger
            .Where(l => l.AccountCode == AccountUnallocatedReconciliationLiability)
            .Sum(l => l.CreditAmount - l.DebitAmount);

        var heldOrderIds = refunds
            .Where(r => r.Status is RefundStatus.Requested or RefundStatus.Approved or RefundStatus.Processed)
            .Select(r => r.OrderId)
            .ToHashSet();

        var accruedEarningsNet = earnings
            .Where(e => e.Status == TeacherEarningStatus.Accrued)
            .Sum(e => e.NetAmount);
        var eligibleUnheldNet = earnings
            .Where(e => e.Status == TeacherEarningStatus.EligibleForPayout &&
                        (!e.OrderId.HasValue || !heldOrderIds.Contains(e.OrderId.Value)))
            .Sum(e => e.NetAmount);
        var refundHeldNet = earnings
            .Where(e => e.Status != TeacherEarningStatus.Voided &&
                        e.OrderId.HasValue &&
                        heldOrderIds.Contains(e.OrderId.Value))
            .Sum(e => e.NetAmount);
        var voidedEarningsNet = earnings
            .Where(e => e.Status == TeacherEarningStatus.Voided)
            .Sum(e => e.NetAmount);

        var recordedInstructions = payouts
            .Where(p => p.Status is TeacherPayoutStatus.Draft or TeacherPayoutStatus.Approved)
            .ToList();
        var processedPayouts = payouts
            .Where(p => p.Status == TeacherPayoutStatus.Processed)
            .ToList();

        var policyNote = commissionPolicyConfigured
            ? "Student tuition receipts are reported as GMV; recognized platform revenue reflects only configured commission postings."
            : "Student tuition receipts are reported as GMV and held in custodial liability; platform commission revenue recognition is pending OD-03 approval.";

        return Results.Ok(new AdminFinanceSummaryResponse(
            CurrencyCode: "LKR",
            GrossMerchandiseVolumeGmv: gmv,
            CompletedPaymentsCount: completedPayments.Count,
            CompletedPaymentsTotal: completedPayments.Sum(p => p.Amount),
            PendingPaymentsCount: pendingPaymentsCount,
            FailedOrCancelledPaymentsCount: failedOrCancelledCount,
            ReconciliationRequiredCount: reconPayments.Count,
            ReconciliationRequiredTotal: reconPayments.Sum(p => p.Amount),
            ChargedbackCount: chargebacks.Count,
            ChargedbackTotal: chargebacks.Sum(p => p.Amount),
            RequestedRefundsCount: requestedRefunds.Count,
            RequestedRefundsTotal: requestedRefunds.Sum(r => r.Amount),
            ApprovedRefundsPendingCompletionCount: approvedRefunds.Count,
            ApprovedRefundsPendingCompletionTotal: approvedRefunds.Sum(r => r.Amount),
            ProcessedRefundsCount: processedRefunds.Count,
            ProcessedRefundsTotal: processedRefundsTotal,
            NetCashCollectedAfterRefundsAndChargebacks: netCollected,
            CommissionPolicyConfigured: commissionPolicyConfigured,
            RecognizedPlatformCommissionRevenue: recognizedCommissionRevenue,
            UnallocatedCustodialGmvLiability: unallocatedCustodialGmv,
            UnallocatedReconciliationLiability: unallocatedReconLiability,
            PolicyStatusNote: policyNote,
            AccruedTeacherEarningsNet: accruedEarningsNet,
            EligibleUnheldTeacherEarningsNet: eligibleUnheldNet,
            RefundHeldTeacherEarningsNet: refundHeldNet,
            VoidedTeacherEarningsNet: voidedEarningsNet,
            RecordedPayoutInstructionsCount: recordedInstructions.Count,
            RecordedPayoutInstructionsTotal: recordedInstructions.Sum(p => p.Amount),
            ProcessedPayoutsCount: processedPayouts.Count,
            ProcessedPayoutsTotal: processedPayouts.Sum(p => p.Amount)));
    }

    // MVP-07-013: GET /api/v1/admin/finance/ledger
    public async Task<IResult> GetAdminFinanceLedgerAsync(
        ClaimsPrincipal principal,
        int? page,
        int? pageSize,
        string? accountCode,
        string? sourceType,
        Guid? sourceId,
        Guid? transactionGroupId,
        Guid? orderId,
        string? entryType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        CancellationToken ct)
    {
        if (await ResolveActiveAdminUserIdAsync(principal, ct) is null)
            return Results.Unauthorized();

        var p = page ?? 1;
        var ps = pageSize ?? 50;
        if (p < 1 || ps < 1 || ps > 100)
            return Problem(StatusCodes.Status400BadRequest, "Page must be >= 1 and pageSize between 1 and 100.");

        var query = db.FinancialLedgerEntries.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(accountCode))
        {
            var code = accountCode.Trim().ToUpperInvariant();
            query = query.Where(l => l.AccountCode == code);
        }

        if (!string.IsNullOrWhiteSpace(sourceType))
        {
            var st = sourceType.Trim();
            query = query.Where(l => l.SourceType == st);
        }

        if (sourceId.HasValue)
            query = query.Where(l => l.SourceId == sourceId.Value);

        if (transactionGroupId.HasValue)
            query = query.Where(l => l.TransactionGroupId == transactionGroupId.Value);

        if (orderId.HasValue)
            query = query.Where(l => l.RelatedOrderId == orderId.Value ||
                                     (l.SourceType == "Order" && l.SourceId == orderId.Value));

        if (!string.IsNullOrWhiteSpace(entryType))
        {
            if (!Enum.TryParse<FinancialEntryType>(entryType.Trim(), true, out var parsedEntryType))
                return Problem(StatusCodes.Status400BadRequest, "EntryType must be Debit or Credit.");
            query = query.Where(l => l.EntryType == parsedEntryType);
        }

        if (fromUtc.HasValue)
            query = query.Where(l => l.CreatedAtUtc >= fromUtc.Value);

        if (toUtc.HasValue)
            query = query.Where(l => l.CreatedAtUtc <= toUtc.Value);

        var totalCount = await query.CountAsync(ct);
        var totalDebits = await query.SumAsync(l => (decimal?)l.DebitAmount, ct) ?? 0m;
        var totalCredits = await query.SumAsync(l => (decimal?)l.CreditAmount, ct) ?? 0m;

        var items = await query
            .OrderByDescending(l => l.CreatedAtUtc)
            .ThenBy(l => l.TransactionGroupId)
            .ThenBy(l => l.EntryType)
            .ThenBy(l => l.Id)
            .Skip((p - 1) * ps)
            .Take(ps)
            .Select(l => new FinancialLedgerEntryDto(
                l.Id,
                l.TransactionGroupId,
                l.RelatedTransactionGroupId,
                l.RelatedOrderId,
                l.EntryType.ToString(),
                l.AccountCode,
                l.DebitAmount,
                l.CreditAmount,
                l.CurrencyCode,
                l.SourceType,
                l.SourceId,
                l.Description,
                l.CreatedAtUtc))
            .ToListAsync(ct);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)ps);

        return Results.Ok(new AdminFinanceLedgerPageResponse(
            Items: items,
            Page: p,
            PageSize: ps,
            TotalCount: totalCount,
            TotalPages: totalPages,
            TotalDebitsInFilter: totalDebits,
            TotalCreditsInFilter: totalCredits,
            IsBalanced: totalDebits == totalCredits));
    }

    // -------------------------------------------------------------------------
    // Internal transactional helpers
    // -------------------------------------------------------------------------

    private Payment ResolveOrAttachPaymentAttempt(Order order, PaymentNotificationPayload payload, DateTimeOffset nowUtc)
    {
        var byProviderTx = order.Payments.FirstOrDefault(p =>
            p.ProviderName == paymentGateway.ProviderName &&
            p.ProviderTransactionId == payload.ProviderPaymentId);

        if (byProviderTx is not null)
        {
            byProviderTx.ProviderMethod = payload.Method ?? byProviderTx.ProviderMethod;
            byProviderTx.LastProviderStatusCode = payload.StatusCode;
            byProviderTx.StatusMessage = payload.StatusMessage ?? byProviderTx.StatusMessage;
            byProviderTx.UpdatedAtUtc = nowUtc;
            return byProviderTx;
        }

        Payment? candidate = null;
        if (!string.IsNullOrWhiteSpace(payload.CustomField1) && Guid.TryParse(payload.CustomField1, out var customPaymentId))
        {
            candidate = order.Payments.FirstOrDefault(p => p.Id == customPaymentId);
        }

        candidate ??= order.Payments
            .Where(p => p.Status == PaymentStatus.Pending && p.ProviderTransactionId.StartsWith("INIT-", StringComparison.Ordinal))
            .OrderByDescending(p => p.CreatedAtUtc)
            .FirstOrDefault();

        if (candidate is not null)
        {
            candidate.ProviderTransactionId = payload.ProviderPaymentId;
            candidate.ProviderMethod = payload.Method;
            candidate.LastProviderStatusCode = payload.StatusCode;
            candidate.StatusMessage = payload.StatusMessage;
            candidate.UpdatedAtUtc = nowUtc;
            return candidate;
        }

        var created = new Payment
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            ProviderName = paymentGateway.ProviderName,
            ProviderTransactionId = payload.ProviderPaymentId,
            ProviderMethod = payload.Method,
            Amount = order.Amount,
            CurrencyCode = order.CurrencyCode,
            Status = PaymentStatus.Pending,
            LastProviderStatusCode = payload.StatusCode,
            StatusMessage = payload.StatusMessage,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
        db.Payments.Add(created);
        order.Payments.Add(created);
        return created;
    }

    private async Task<bool> ApplySuccessOutcomeAsync(
        Order order,
        Payment payment,
        PaymentNotificationPayload payload,
        string traceId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        if (order.Status == OrderStatus.Paid && payment.Status == PaymentStatus.Completed)
        {
            return true;
        }

        if (order.Status is OrderStatus.Refunded or OrderStatus.Chargedback or OrderStatus.ReconciliationRequired)
        {
            return true;
        }

        var batch = await db.ClassBatches
            .Include(b => b.ClassOffering)
            .FirstOrDefaultAsync(b => b.Id == order.BatchId, ct);

        var reservation = await db.BatchSeatReservations
            .Where(r => r.OrderId == order.Id)
            .OrderByDescending(r => r.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        // Expire stale reservations of OTHER students on this batch first
        var otherStaleReservations = await db.BatchSeatReservations
            .Where(r => r.BatchId == order.BatchId &&
                        r.OrderId != order.Id &&
                        r.Status == SeatReservationStatus.Pending &&
                        r.ExpiresAtUtc <= nowUtc)
            .ToListAsync(ct);
        foreach (var stale in otherStaleReservations)
        {
            stale.Status = SeatReservationStatus.Expired;
        }

        var existingEnrollment = await db.Enrollments
            .FirstOrDefaultAsync(e => e.BatchId == order.BatchId &&
                                      e.StudentId == order.StudentId &&
                                      e.Status == EnrollmentStatus.Active, ct);

        var reservationValid = reservation is not null &&
                               (reservation.Status == SeatReservationStatus.Confirmed ||
                                (reservation.Status == SeatReservationStatus.Pending && reservation.ExpiresAtUtc > nowUtc)) &&
                               order.Status == OrderStatus.Pending &&
                               (!order.ExpiresAtUtc.HasValue || order.ExpiresAtUtc.Value > nowUtc);

        var maxCapacity = batch is null
            ? 0
            : Math.Clamp(Math.Min(batch.Capacity, order.PricingPolicy?.MaximumBatchCapacity ?? 20), 1, 20);

        var activeEnrolledCount = await db.Enrollments.AsNoTracking()
            .Where(e => e.BatchId == order.BatchId && e.Status == EnrollmentStatus.Active)
            .Select(e => e.StudentId)
            .Distinct()
            .CountAsync(ct);

        var batchStillOpen = batch is not null &&
                             batch.ClassOffering.Status == ClassStatus.Published &&
                             batch.Status is BatchStatus.Scheduled or BatchStatus.Ongoing;

        var canActivateSeat = existingEnrollment is not null ||
                              (reservationValid && batchStillOpen && activeEnrolledCount < maxCapacity);

        if (!canActivateSeat)
        {
            if (reservation is not null && reservation.Status == SeatReservationStatus.Pending)
            {
                reservation.Status = SeatReservationStatus.Expired;
            }

            payment.Status = PaymentStatus.ReconciliationRequired;
            payment.VerifiedAtUtc = nowUtc;
            order.Status = OrderStatus.ReconciliationRequired;
            order.PaidAtUtc = nowUtc;
            order.ReconciliationReason = !reservationValid
                ? "Gateway payment succeeded after the seat reservation expired. Operations reconciliation or manual refund required."
                : "Gateway payment succeeded when batch capacity or batch publication was no longer available. Operations reconciliation required.";

            var reconLedgerExists = await db.FinancialLedgerEntries.AsNoTracking()
                .AnyAsync(l => l.SourceType == "Payment" && l.SourceId == payment.Id, ct);
            if (!reconLedgerExists)
            {
                var reconTxGroup = Guid.NewGuid();
                db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
                {
                    Id = Guid.NewGuid(),
                    TransactionGroupId = reconTxGroup,
                    RelatedOrderId = order.Id,
                    EntryType = FinancialEntryType.Debit,
                    AccountCode = AccountCashClearing,
                    DebitAmount = payment.Amount,
                    CreditAmount = 0m,
                    CurrencyCode = payment.CurrencyCode,
                    SourceType = "Payment",
                    SourceId = payment.Id,
                    Description = $"Verified late/unallocated payment receipt ({payload.ProviderPaymentId}) requiring reconciliation",
                    CreatedAtUtc = nowUtc
                });
                db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
                {
                    Id = Guid.NewGuid(),
                    TransactionGroupId = reconTxGroup,
                    RelatedOrderId = order.Id,
                    EntryType = FinancialEntryType.Credit,
                    AccountCode = AccountUnallocatedReconciliationLiability,
                    DebitAmount = 0m,
                    CreditAmount = payment.Amount,
                    CurrencyCode = payment.CurrencyCode,
                    SourceType = "Payment",
                    SourceId = payment.Id,
                    Description = $"Suspense liability for late/over-capacity order {order.Id}",
                    CreatedAtUtc = nowUtc
                });
            }

            AddAudit(
                null,
                "PaymentReconciliationRequired",
                "Order",
                order.Id.ToString(),
                order.ReconciliationReason,
                null,
                new { OrderId = order.Id, PaymentId = payment.Id, payload.ProviderPaymentId, payment.Amount, payment.CurrencyCode },
                traceId,
                nowUtc);

            await NotifyAdminsAsync(
                "PaymentReconciliationRequired",
                "Urgent: Paid order requires seat/refund reconciliation",
                $"Order {order.Id} received verified PayHere payment ({payment.CurrencyCode} {payment.Amount:0.00}) after hold expiry or capacity limit.",
                "Order",
                order.Id,
                nowUtc,
                ct);

            return false;
        }

        // Seat valid: confirm seat, activate single enrollment, mark Paid, and post balanced ledger
        if (reservation is not null)
        {
            reservation.Status = SeatReservationStatus.Confirmed;
        }

        if (existingEnrollment is null)
        {
            var accessStart = batch is not null
                ? new DateTimeOffset(batch.StartsOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
                : nowUtc;
            var accessEnd = batch is not null
                ? new DateTimeOffset(batch.EndsOn.ToDateTime(new TimeOnly(23, 59, 59)), TimeSpan.Zero)
                : (DateTimeOffset?)null;

            db.Enrollments.Add(new Enrollment
            {
                Id = Guid.NewGuid(),
                StudentId = order.StudentId,
                BatchId = order.BatchId,
                OrderId = order.Id,
                Status = EnrollmentStatus.Active,
                AccessStartsAtUtc = accessStart > nowUtc ? accessStart : nowUtc,
                AccessEndsAtUtc = accessEnd,
                EnrolledAtUtc = nowUtc
            });
        }

        payment.Status = PaymentStatus.Completed;
        payment.VerifiedAtUtc = nowUtc;
        order.Status = OrderStatus.Paid;
        order.PaidAtUtc = nowUtc;
        order.ReconciliationReason = null;

        var ledgerAlreadyPosted = await db.FinancialLedgerEntries.AsNoTracking()
            .AnyAsync(l => l.SourceType == "Payment" && l.SourceId == payment.Id, ct);

        if (!ledgerAlreadyPosted)
        {
            var txGroupId = Guid.NewGuid();
            db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
            {
                Id = Guid.NewGuid(),
                TransactionGroupId = txGroupId,
                RelatedOrderId = order.Id,
                EntryType = FinancialEntryType.Debit,
                AccountCode = AccountCashClearing,
                DebitAmount = payment.Amount,
                CreditAmount = 0m,
                CurrencyCode = payment.CurrencyCode,
                SourceType = "Payment",
                SourceId = payment.Id,
                Description = $"Verified gateway tuition receipt ({payload.ProviderPaymentId})",
                CreatedAtUtc = nowUtc
            });
            db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
            {
                Id = Guid.NewGuid(),
                TransactionGroupId = txGroupId,
                RelatedOrderId = order.Id,
                EntryType = FinancialEntryType.Credit,
                AccountCode = AccountTuitionGmvLiability,
                DebitAmount = 0m,
                CreditAmount = payment.Amount,
                CurrencyCode = payment.CurrencyCode,
                SourceType = "Payment",
                SourceId = payment.Id,
                Description = $"Gross class tuition GMV custodial liability for order {order.Id}",
                CreatedAtUtc = nowUtc
            });

            if (Policy.CommissionPolicyApproved && order.PricingPolicy is not null && batch is not null)
            {
                var earningExists = await db.TeacherEarnings.AsNoTracking()
                    .AnyAsync(e => e.OrderId == order.Id, ct);

                if (!earningExists)
                {
                    var commissionBase = order.SubtotalAmount > 0m ? order.SubtotalAmount : order.Amount;
                    var commissionAmt = decimal.Round(
                        commissionBase * (order.PricingPolicy.CommissionPercentage / 100m),
                        2,
                        MidpointRounding.AwayFromZero);
                    var netTeacherAmt = commissionBase - commissionAmt;

                    db.TeacherEarnings.Add(new TeacherEarning
                    {
                        Id = Guid.NewGuid(),
                        TeacherProfileId = batch.ClassOffering.TeacherProfileId,
                        BatchId = batch.Id,
                        OrderId = order.Id,
                        EligibleCompletedHours = order.BillableHoursSnapshot,
                        GrossAmount = commissionBase,
                        CommissionAmount = commissionAmt,
                        NetAmount = netTeacherAmt,
                        Status = Policy.EarningsImmediatelyEligibleForPayout
                            ? TeacherEarningStatus.EligibleForPayout
                            : TeacherEarningStatus.Accrued,
                        CalculatedAtUtc = nowUtc
                    });

                    db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
                    {
                        Id = Guid.NewGuid(),
                        TransactionGroupId = txGroupId,
                        RelatedOrderId = order.Id,
                        EntryType = FinancialEntryType.Debit,
                        AccountCode = AccountTuitionGmvLiability,
                        DebitAmount = commissionBase,
                        CreditAmount = 0m,
                        CurrencyCode = payment.CurrencyCode,
                        SourceType = "Payment",
                        SourceId = payment.Id,
                        Description = "Allocation of verified tuition GMV to commission and teacher payable",
                        CreatedAtUtc = nowUtc
                    });

                    if (commissionAmt > 0m)
                    {
                        db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
                        {
                            Id = Guid.NewGuid(),
                            TransactionGroupId = txGroupId,
                            RelatedOrderId = order.Id,
                            EntryType = FinancialEntryType.Credit,
                            AccountCode = AccountPlatformCommissionRevenue,
                            DebitAmount = 0m,
                            CreditAmount = commissionAmt,
                            CurrencyCode = payment.CurrencyCode,
                            SourceType = "Payment",
                            SourceId = payment.Id,
                            Description = $"Recognized platform commission ({order.PricingPolicy.CommissionPercentage:0.##}%)",
                            CreatedAtUtc = nowUtc
                        });
                    }

                    if (netTeacherAmt > 0m)
                    {
                        db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
                        {
                            Id = Guid.NewGuid(),
                            TransactionGroupId = txGroupId,
                            RelatedOrderId = order.Id,
                            EntryType = FinancialEntryType.Credit,
                            AccountCode = AccountTeacherEarningsPayable,
                            DebitAmount = 0m,
                            CreditAmount = netTeacherAmt,
                            CurrencyCode = payment.CurrencyCode,
                            SourceType = "Payment",
                            SourceId = payment.Id,
                            Description = "Accrued teacher net share payable",
                            CreatedAtUtc = nowUtc
                        });
                    }
                }
            }
        }

        AddAudit(
            null,
            "PaymentVerifiedAndEnrolled",
            "Order",
            order.Id.ToString(),
            $"Verified PayHere payment {payload.ProviderPaymentId} and activated batch enrollment.",
            null,
            new { OrderId = order.Id, PaymentId = payment.Id, payload.ProviderPaymentId, payment.Amount, payment.CurrencyCode },
            traceId,
            nowUtc);

        return false;
    }

    private async Task ApplyCancelledOutcomeAsync(
        Order order,
        Payment payment,
        string traceId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        if (order.Status != OrderStatus.Pending)
            return;

        payment.Status = PaymentStatus.Cancelled;
        payment.UpdatedAtUtc = nowUtc;
        order.Status = OrderStatus.Cancelled;

        var holds = await db.BatchSeatReservations
            .Where(r => r.OrderId == order.Id && r.Status == SeatReservationStatus.Pending)
            .ToListAsync(ct);
        foreach (var hold in holds)
        {
            hold.Status = SeatReservationStatus.Cancelled;
        }

        AddAudit(
            null,
            "PaymentCancelled",
            "Order",
            order.Id.ToString(),
            "Gateway reported cancelled checkout; released seat reservation.",
            null,
            new { OrderId = order.Id, PaymentId = payment.Id },
            traceId,
            nowUtc);
    }

    private async Task ApplyFailedOutcomeAsync(
        Order order,
        Payment payment,
        string traceId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        if (order.Status != OrderStatus.Pending)
            return;

        payment.Status = PaymentStatus.Failed;
        payment.UpdatedAtUtc = nowUtc;

        if (order.ExpiresAtUtc.HasValue && order.ExpiresAtUtc.Value <= nowUtc)
        {
            order.Status = OrderStatus.Expired;
            var holds = await db.BatchSeatReservations
                .Where(r => r.OrderId == order.Id && r.Status == SeatReservationStatus.Pending)
                .ToListAsync(ct);
            foreach (var hold in holds)
            {
                hold.Status = SeatReservationStatus.Expired;
            }
        }

        AddAudit(
            null,
            "PaymentFailed",
            "Payment",
            payment.Id.ToString(),
            "Gateway reported failed payment attempt; no access granted.",
            null,
            new { OrderId = order.Id, PaymentId = payment.Id },
            traceId,
            nowUtc);
    }

    private async Task ApplyChargebackOutcomeAsync(
        Order order,
        Payment payment,
        string traceId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        if (order.Status == OrderStatus.Chargedback && payment.Status == PaymentStatus.Chargedback)
            return;

        var wasSettled = payment.Status is PaymentStatus.Completed or PaymentStatus.ReconciliationRequired ||
                         order.Status is OrderStatus.Paid or OrderStatus.ReconciliationRequired;

        payment.Status = PaymentStatus.Chargedback;
        payment.UpdatedAtUtc = nowUtc;
        order.Status = OrderStatus.Chargedback;

        var activeEnrollments = await db.Enrollments
            .Where(e => e.OrderId == order.Id && e.Status == EnrollmentStatus.Active)
            .ToListAsync(ct);
        foreach (var enrollment in activeEnrollments)
        {
            enrollment.Status = EnrollmentStatus.Cancelled;
            enrollment.UpdatedAtUtc = nowUtc;
        }

        var unpaidEarnings = await db.TeacherEarnings
            .Where(e => e.OrderId == order.Id && e.Status != TeacherEarningStatus.PaidOut)
            .ToListAsync(ct);
        foreach (var earning in unpaidEarnings)
        {
            earning.Status = TeacherEarningStatus.Voided;
        }

        if (wasSettled)
        {
            var cbLedgerExists = await db.FinancialLedgerEntries.AsNoTracking()
                .AnyAsync(l => l.SourceType == "Chargeback" && l.SourceId == payment.Id, ct);

            if (!cbLedgerExists)
            {
                var originalEntries = await db.FinancialLedgerEntries.AsNoTracking()
                    .Where(l => l.SourceType == "Payment" && l.SourceId == payment.Id)
                    .ToListAsync(ct);

                var originalGroupId = originalEntries.FirstOrDefault()?.TransactionGroupId;
                var reversalGroupId = Guid.NewGuid();

                if (originalEntries.Count > 0)
                {
                    foreach (var orig in originalEntries)
                    {
                        db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
                        {
                            Id = Guid.NewGuid(),
                            TransactionGroupId = reversalGroupId,
                            RelatedTransactionGroupId = originalGroupId,
                            RelatedOrderId = order.Id,
                            EntryType = orig.EntryType == FinancialEntryType.Debit
                                ? FinancialEntryType.Credit
                                : FinancialEntryType.Debit,
                            AccountCode = orig.AccountCode,
                            DebitAmount = orig.CreditAmount,
                            CreditAmount = orig.DebitAmount,
                            CurrencyCode = orig.CurrencyCode,
                            SourceType = "Chargeback",
                            SourceId = payment.Id,
                            Description = $"Chargeback reversal of ledger entry {orig.Id}",
                            CreatedAtUtc = nowUtc
                        });
                    }
                }
                else
                {
                    db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
                    {
                        Id = Guid.NewGuid(),
                        TransactionGroupId = reversalGroupId,
                        RelatedOrderId = order.Id,
                        EntryType = FinancialEntryType.Debit,
                        AccountCode = AccountTuitionGmvLiability,
                        DebitAmount = payment.Amount,
                        CreditAmount = 0m,
                        CurrencyCode = payment.CurrencyCode,
                        SourceType = "Chargeback",
                        SourceId = payment.Id,
                        Description = $"Chargeback reversal for order {order.Id}",
                        CreatedAtUtc = nowUtc
                    });
                    db.FinancialLedgerEntries.Add(new FinancialLedgerEntry
                    {
                        Id = Guid.NewGuid(),
                        TransactionGroupId = reversalGroupId,
                        RelatedOrderId = order.Id,
                        EntryType = FinancialEntryType.Credit,
                        AccountCode = AccountCashClearing,
                        DebitAmount = 0m,
                        CreditAmount = payment.Amount,
                        CurrencyCode = payment.CurrencyCode,
                        SourceType = "Chargeback",
                        SourceId = payment.Id,
                        Description = $"Chargeback cash clearing outflow for order {order.Id}",
                        CreatedAtUtc = nowUtc
                    });
                }
            }
        }

        AddAudit(
            null,
            "PaymentChargedback",
            "Order",
            order.Id.ToString(),
            "Gateway reported chargeback; revoked enrollment, voided unpaid earnings, and posted append-only ledger reversal.",
            null,
            new { OrderId = order.Id, PaymentId = payment.Id, payment.Amount, payment.CurrencyCode },
            traceId,
            nowUtc);

        await NotifyAdminsAsync(
            "PaymentChargedback",
            "Alert: Payment chargeback recorded",
            $"PayHere reported a chargeback ({payment.CurrencyCode} {payment.Amount:0.00}) on order {order.Id}.",
            "Order",
            order.Id,
            nowUtc,
            ct);
    }

    private async Task ExpireStaleBatchHoldsInternalAsync(
        Guid batchId,
        Guid studentId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var staleReservations = await db.BatchSeatReservations
            .Where(r => (r.BatchId == batchId || r.StudentId == studentId) &&
                        r.Status == SeatReservationStatus.Pending &&
                        r.ExpiresAtUtc <= nowUtc)
            .ToListAsync(ct);

        foreach (var r in staleReservations)
        {
            r.Status = SeatReservationStatus.Expired;
        }

        var staleOrders = await db.Orders
            .Where(o => (o.BatchId == batchId || o.StudentId == studentId) &&
                        o.Status == OrderStatus.Pending &&
                        o.ExpiresAtUtc != null &&
                        o.ExpiresAtUtc <= nowUtc)
            .ToListAsync(ct);

        foreach (var o in staleOrders)
        {
            o.Status = OrderStatus.Expired;
        }

        if (staleReservations.Count > 0 || staleOrders.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task ExpireSingleOrderHoldAsync(Order order, DateTimeOffset nowUtc, CancellationToken ct)
    {
        order.Status = OrderStatus.Expired;
        var reservations = await db.BatchSeatReservations
            .Where(r => r.OrderId == order.Id && r.Status == SeatReservationStatus.Pending && r.ExpiresAtUtc <= nowUtc)
            .ToListAsync(ct);
        foreach (var r in reservations)
        {
            r.Status = SeatReservationStatus.Expired;
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<CheckoutOrderDetailResponse?> BuildOrderDetailDtoAsync(
        Guid orderId,
        bool resumedExisting,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct);

        if (order is null) return null;

        var batchRow = await (
            from b in db.ClassBatches.AsNoTracking()
            join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
            join tp in db.TeacherProfiles.AsNoTracking() on c.TeacherProfileId equals tp.Id
            join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
            where b.Id == order.BatchId
            select new { b.Id, ClassOfferingId = c.Id, c.Title, c.Grade, c.Medium, TeacherName = u.FullName, b.BatchName, b.StartsOn, b.EndsOn }
        ).FirstOrDefaultAsync(ct);

        var reservation = await db.BatchSeatReservations.AsNoTracking()
            .Where(r => r.OrderId == order.Id)
            .OrderByDescending(r => r.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        var latestPayment = order.Payments
            .OrderByDescending(p => p.CreatedAtUtc)
            .FirstOrDefault();

        var subtotal = order.SubtotalAmount > 0m ? order.SubtotalAmount : order.Amount;
        var classTitle = order.ClassTitleSnapshot ?? batchRow?.Title ?? "Class";
        var batchName = order.BatchNameSnapshot ?? batchRow?.BatchName ?? "Batch";
        var expUtc = reservation?.ExpiresAtUtc ?? order.ExpiresAtUtc;
        var remainingSeconds = order.Status == OrderStatus.Pending && expUtc.HasValue
            ? Math.Max(0L, (long)Math.Floor((expUtc.Value - nowUtc).TotalSeconds))
            : 0L;

        var lineItem = new CheckoutOrderLineItemDto(
            Description: $"{classTitle} — {batchName}",
            BillableHours: order.BillableHoursSnapshot,
            HourlyRate: order.HourlyRateSnapshot,
            TotalSessions: order.TotalSessionsSnapshot,
            LineAmount: subtotal,
            CurrencyCode: order.CurrencyCode);

        return new CheckoutOrderDetailResponse(
            OrderId: order.Id,
            StudentId: order.StudentId,
            ClassOfferingId: batchRow?.ClassOfferingId ?? Guid.Empty,
            ClassTitle: classTitle,
            Grade: batchRow?.Grade ?? 12,
            Medium: batchRow?.Medium ?? string.Empty,
            TeacherName: batchRow?.TeacherName ?? string.Empty,
            BatchId: order.BatchId,
            BatchName: batchName,
            LineItems: [lineItem],
            SubtotalAmount: subtotal,
            PlatformFeeAmount: order.PlatformFeeAmount,
            TaxAmount: order.TaxAmount,
            TotalAmount: order.Amount,
            CurrencyCode: order.CurrencyCode,
            AccessStartsOn: order.AccessStartsOnSnapshot ?? batchRow?.StartsOn,
            AccessEndsOn: order.AccessEndsOnSnapshot ?? batchRow?.EndsOn,
            RefundPolicyApproved: Policy.RefundPolicyApproved,
            RefundTerms: order.RefundTermsSnapshot ?? Policy.GetRefundTermsDisclosure(),
            SeatReservationId: reservation?.Id,
            SeatReservationStatus: reservation?.Status.ToString() ?? "None",
            ReservationExpiresAtUtc: expUtc,
            RemainingReservationSeconds: remainingSeconds,
            Status: order.Status.ToString(),
            ReconciliationReason: order.ReconciliationReason,
            ResumedExistingOrder: resumedExisting,
            LatestPaymentId: latestPayment?.Id,
            LatestPaymentStatus: latestPayment?.Status.ToString(),
            CreatedAtUtc: order.CreatedAtUtc,
            PaidAtUtc: order.PaidAtUtc,
            LocalSimulationAvailable: IsLocalSimulationAvailable());
    }

    private async Task<StudentRefundItemResponse> BuildStudentRefundDtoAsync(
        Refund refund,
        Order order,
        CancellationToken ct)
    {
        var batchRow = await (
            from b in db.ClassBatches.AsNoTracking()
            join c in db.ClassOfferings.AsNoTracking() on b.ClassOfferingId equals c.Id
            where b.Id == order.BatchId
            select new { ClassOfferingId = c.Id, c.Title, b.BatchName }
        ).FirstOrDefaultAsync(ct);

        return new StudentRefundItemResponse(
            RefundId: refund.Id,
            OrderId: refund.OrderId,
            PaymentId: refund.PaymentId,
            ClassOfferingId: batchRow?.ClassOfferingId ?? Guid.Empty,
            ClassTitle: order.ClassTitleSnapshot ?? batchRow?.Title ?? "Class",
            BatchId: order.BatchId,
            BatchName: order.BatchNameSnapshot ?? batchRow?.BatchName ?? "Batch",
            Amount: refund.Amount,
            CurrencyCode: refund.CurrencyCode ?? order.CurrencyCode,
            Status: refund.Status.ToString(),
            Reason: refund.Reason,
            ReviewReason: refund.ReviewReason,
            ExternalReference: refund.ExternalReference,
            CreatedAtUtc: refund.CreatedAtUtc,
            ReviewedAtUtc: refund.ReviewedAtUtc,
            CompletedAtUtc: refund.CompletedAtUtc,
            ProcessingNote: "Manual refund requests are reviewed by Finance/Admin; submitting a request does not automatically transfer money.");
    }

    private static (int TotalSessions, decimal BillableHours) CalculateBillableHours(ClassBatch batch)
    {
        var totalOccurrences = 0;
        var totalHours = 0m;

        foreach (var s in batch.BatchSchedules)
        {
            var effectiveFrom = s.EffectiveFrom > batch.StartsOn ? s.EffectiveFrom : batch.StartsOn;
            var effectiveTo = s.EffectiveTo.HasValue && s.EffectiveTo.Value < batch.EndsOn
                ? s.EffectiveTo.Value
                : batch.EndsOn;

            if (effectiveFrom > effectiveTo)
                continue;

            var durationHours = (decimal)(s.EndTime - s.StartTime).TotalHours;
            if (durationHours <= 0m)
                continue;

            var occurrences = 0;
            for (var d = effectiveFrom; d <= effectiveTo; d = d.AddDays(1))
            {
                if (d.DayOfWeek == s.DayOfWeek)
                {
                    occurrences++;
                }
            }

            totalOccurrences += occurrences;
            totalHours += occurrences * durationHours;
        }

        return (totalOccurrences, totalHours);
    }

    private async Task<(StudentProfile Student, ApplicationUser User)?> ResolveActiveStudentAsync(
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (!userId.HasValue) return null;

        var row = await (
            from sp in db.StudentProfiles.AsNoTracking()
            join u in db.Users.AsNoTracking() on sp.UserId equals u.Id
            where sp.UserId == userId.Value && u.IsActive && u.SuspendedAtUtc == null
            select new { sp, u }
        ).FirstOrDefaultAsync(ct);

        return row is null ? null : (row.sp, row.u);
    }

    private async Task<(TeacherProfile Teacher, ApplicationUser User)?> ResolveActiveTeacherAsync(
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (!userId.HasValue) return null;

        var row = await (
            from tp in db.TeacherProfiles.AsNoTracking()
            join u in db.Users.AsNoTracking() on tp.UserId equals u.Id
            where tp.UserId == userId.Value && u.IsActive && u.SuspendedAtUtc == null
            select new { tp, u }
        ).FirstOrDefaultAsync(ct);

        return row is null ? null : (row.tp, row.u);
    }

    private async Task<Guid?> ResolveActiveAdminUserIdAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var userId = GetUserId(principal);
        if (!userId.HasValue || !principal.IsInRole(UserRoles.Admin)) return null;

        var active = await db.Users.AsNoTracking()
            .AnyAsync(u => u.Id == userId.Value && u.IsActive && u.SuspendedAtUtc == null, ct);

        return active ? userId.Value : null;
    }

    private async Task NotifyAdminsAsync(
        string type,
        string title,
        string message,
        string relatedEntityType,
        Guid relatedEntityId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var admins = await userManager.GetUsersInRoleAsync(UserRoles.Admin);
        foreach (var admin in admins.Where(a => a.IsActive && a.SuspendedAtUtc == null))
        {
            db.Notifications.Add(new Notification
            {
                Id = Guid.NewGuid(),
                UserId = admin.Id,
                Type = type,
                Title = title,
                Message = message,
                RelatedEntityType = relatedEntityType,
                RelatedEntityId = relatedEntityId,
                IsRead = false,
                CreatedAtUtc = nowUtc
            });
        }
    }

    private void AddAudit(
        Guid? actorUserId,
        string actionType,
        string entityType,
        string entityId,
        string description,
        object? before,
        object? after,
        string correlationId,
        DateTimeOffset nowUtc)
    {
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            ActionType = actionType,
            EntityType = entityType,
            EntityId = entityId,
            Description = description,
            BeforeData = before is null ? null : JsonSerializer.Serialize(before, AuditJsonOpts),
            AfterData = after is null ? null : JsonSerializer.Serialize(after, AuditJsonOpts),
            CorrelationId = correlationId,
            CreatedAtUtc = nowUtc
        });
    }

    private static Guid? GetUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static (string FirstName, string LastName) SplitFullName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            return ("Student", "Member");
        var parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 1
            ? (parts[0], "Member")
            : (parts[0], string.Join(' ', parts.Skip(1)));
    }

    private static PaymentsPagedResult<T> ToPagedResult<T>(IReadOnlyList<T> items, int page, int pageSize, int totalCount) =>
        new(
            Items: items,
            Page: page,
            PageSize: pageSize,
            TotalCount: totalCount,
            TotalPages: totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize));

    private static IResult Problem(int statusCode, string detail) =>
        Results.Problem(statusCode: statusCode, detail: detail);
}
