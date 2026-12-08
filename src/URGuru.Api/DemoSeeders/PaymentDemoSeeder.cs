using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class PaymentDemoSeeder(URGuruDbContext db)
{
    public async Task SeedAsync(DemoSeedContext ctx)
    {
        if (!ctx.Options.EnablePaymentData)
        {
            return;
        }

        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var policy = ctx.ActivePricingPolicy;

        if (policy is null)
        {
            ctx.Warnings.Add("No active PricingPolicy resolved; skipping Payments & Orders seeding.");
            return;
        }

        // Student index 1 (student.new@example.com) must keep 0 enrollments/orders for onboarding demo!
        var eligibleStudents = ctx.Students
            .Where(s => !string.Equals(s.User.Email, DemoSeedConstants.StudentNewEmail, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var enrollableBatches = ctx.Batches
            .Where(b => b.Status is BatchStatus.Ongoing or BatchStatus.Scheduled or BatchStatus.Completed)
            .OrderBy(b => b.Status == BatchStatus.Ongoing ? 0 : b.Status == BatchStatus.Scheduled ? 1 : 2)
            .ToList();

        if (eligibleStudents.Count == 0 || enrollableBatches.Count == 0)
        {
            ctx.Warnings.Add("Insufficient students or enrollable batches; skipping Payments seeding.");
            return;
        }

        var existingOccupiedByBatch = await db.Enrollments
            .Where(e => e.Status == EnrollmentStatus.Active || e.Status == EnrollmentStatus.Pending)
            .GroupBy(e => e.BatchId)
            .Select(g => new { BatchId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.BatchId, x => x.Count, ct);

        var targetPaymentCount = Math.Clamp(ctx.Options.PaymentCount, 1, 200);
        var usedPairs = new HashSet<(Guid StudentId, Guid BatchId)>();

        // Pre-populate usedPairs from any existing orders in DB to maintain clean idempotency
        var existingOrderPairs = await db.Orders
            .Select(o => new { o.StudentId, o.BatchId })
            .ToListAsync(ct);
        foreach (var pair in existingOrderPairs)
        {
            usedPairs.Add((pair.StudentId, pair.BatchId));
        }

        var offeringMap = ctx.Offerings.ToDictionary(o => o.Id);
        var sequence = 0;

        // First prioritize student.demo@example.com & student.xact@example.com so presentation dashboards look rich
        for (var round = 0; round < 6 && ctx.Payments.Count < targetPaymentCount; round++)
        {
            for (var sIdx = 0; sIdx < eligibleStudents.Count && ctx.Payments.Count < targetPaymentCount; sIdx++)
            {
                var student = eligibleStudents[sIdx];
                // Keep student.demo@example.com (sIdx == 0) active in up to 4 batches
                if (round >= 4 && sIdx != 0)
                {
                    continue;
                }

                var batch = enrollableBatches[(sIdx * 3 + round * 7) % enrollableBatches.Count];
                if (!usedPairs.Add((student.Profile.Id, batch.Id)))
                {
                    // Check if already seeded by us in an earlier run
                    var existingOrder = await db.Orders
                        .FirstOrDefaultAsync(o => o.StudentId == student.Profile.Id && o.BatchId == batch.Id, ct);
                    if (existingOrder is not null && !ctx.Orders.Any(o => o.Id == existingOrder.Id))
                    {
                        ctx.Orders.Add(existingOrder);
                        ctx.Track("Orders", existingOrder.Id, false);
                        var ep = await db.Payments.FirstOrDefaultAsync(p => p.OrderId == existingOrder.Id, ct);
                        if (ep is not null)
                        {
                            ctx.Payments.Add(ep);
                            ctx.Track("Payments", ep.Id, false);
                        }
                    }
                    continue;
                }

                sequence++;
                // Determine payment outcome distribution (~80% Completed, ~8% Pending, ~8% Failed, ~4% Cancelled)
                var (orderStatus, paymentStatus, providerStatusCode, statusMsg) = (sequence % 25) switch
                {
                    6 or 19 => (OrderStatus.Pending, PaymentStatus.Pending, 0, "Awaiting PayHere sandbox checkout confirmation."),
                    12 or 23 => (OrderStatus.Cancelled, PaymentStatus.Failed, -2, "Insufficient card authorization during demo test."),
                    24 => (OrderStatus.Cancelled, PaymentStatus.Cancelled, -1, "Checkout cancelled by student before authorization."),
                    _ => (OrderStatus.Paid, PaymentStatus.Completed, 2, "PayHere sandbox verification completed.")
                };

                // Enforce batch capacity for Paid/Pending seats so active occupancy never exceeds Capacity
                var occupied = existingOccupiedByBatch.GetValueOrDefault(batch.Id);
                if (orderStatus == OrderStatus.Paid && occupied >= batch.Capacity)
                {
                    orderStatus = OrderStatus.Cancelled;
                    paymentStatus = PaymentStatus.Cancelled;
                    providerStatusCode = -1;
                    statusMsg = "Batch reached maximum capacity; checkout closed cleanly.";
                }

                if (orderStatus == OrderStatus.Paid && batch.Status is BatchStatus.Ongoing or BatchStatus.Scheduled)
                {
                    existingOccupiedByBatch[batch.Id] = occupied + 1;
                }

                var orderId = DemoSeedConstants.GuidFor($"order:{student.Profile.Id:N}:{batch.Id:N}");
                var paymentId = DemoSeedConstants.GuidFor($"payment:{orderId:N}");
                var eventId = DemoSeedConstants.GuidFor($"payment-event:{paymentId:N}");

                var createdAt = now.AddDays(-(38 - (sequence % 34)));
                var billableHours = batch.BatchSchedules.Count > 1 ? 4.00m : 2.00m;
                var totalSessions = batch.BatchSchedules.Count > 1 ? 16 : 8;
                var subtotal = decimal.Round(policy.HourlyRate * billableHours, 2, MidpointRounding.AwayFromZero);
                offeringMap.TryGetValue(batch.ClassOfferingId, out var offering);

                var order = new Order
                {
                    Id = orderId,
                    StudentId = student.Profile.Id,
                    BatchId = batch.Id,
                    PricingPolicyId = policy.Id,
                    HourlyRateSnapshot = policy.HourlyRate,
                    BillableHoursSnapshot = billableHours,
                    TotalSessionsSnapshot = totalSessions,
                    SubtotalAmount = subtotal,
                    PlatformFeeAmount = 0m,
                    TaxAmount = 0m,
                    Amount = subtotal,
                    CurrencyCode = "LKR",
                    ClassTitleSnapshot = offering?.Title ?? "A/L Tuition Class",
                    BatchNameSnapshot = batch.BatchName,
                    AccessStartsOnSnapshot = batch.StartsOn,
                    AccessEndsOnSnapshot = batch.EndsOn,
                    RefundTermsSnapshot = "Demo policy: full manual refund review within 7 days of enrollment.",
                    ClientRequestId = $"demo-req-{sequence:D4}",
                    Status = orderStatus,
                    ExpiresAtUtc = createdAt.AddMinutes(15),
                    PaidAtUtc = orderStatus == OrderStatus.Paid ? createdAt.AddMinutes(3) : null,
                    CreatedAtUtc = createdAt
                };

                var payment = new Payment
                {
                    Id = paymentId,
                    OrderId = order.Id,
                    ProviderName = "PayHere",
                    ProviderTransactionId = $"PH-DEMO-{sequence:D6}",
                    ProviderMethod = sequence % 3 == 0 ? "LANKAQR" : "VISA",
                    LastProviderStatusCode = providerStatusCode,
                    StatusMessage = statusMsg,
                    Amount = subtotal,
                    CurrencyCode = "LKR",
                    Status = paymentStatus,
                    IdempotencyKey = $"demo-pay-idem-{sequence:D4}",
                    VerifiedAtUtc = paymentStatus == PaymentStatus.Completed ? createdAt.AddMinutes(3) : null,
                    CreatedAtUtc = createdAt,
                    UpdatedAtUtc = createdAt.AddMinutes(3)
                };

                var paymentEvent = new PaymentEvent
                {
                    Id = eventId,
                    PaymentId = payment.Id,
                    OrderId = order.Id,
                    ProviderName = "PayHere",
                    ProviderEventId = $"EVT-DEMO-{sequence:D6}",
                    EventType = paymentStatus == PaymentStatus.Completed ? "PaymentCompleted" : "PaymentStatusUpdate",
                    ProviderStatusCode = providerStatusCode,
                    ProcessingStatus = PaymentEventProcessingStatus.Processed,
                    DiagnosticMessage = statusMsg,
                    ReceivedAtUtc = createdAt.AddMinutes(3),
                    ProcessedAtUtc = createdAt.AddMinutes(3)
                };

                var reservation = new BatchSeatReservation
                {
                    Id = DemoSeedConstants.GuidFor($"seat-res:{order.Id:N}"),
                    StudentId = student.Profile.Id,
                    BatchId = batch.Id,
                    OrderId = order.Id,
                    Status = orderStatus switch
                    {
                        OrderStatus.Paid => SeatReservationStatus.Confirmed,
                        OrderStatus.Pending => SeatReservationStatus.Pending,
                        _ => SeatReservationStatus.Cancelled
                    },
                    ExpiresAtUtc = orderStatus == OrderStatus.Pending ? now.AddMinutes(15) : createdAt.AddMinutes(15),
                    CreatedAtUtc = createdAt
                };

                db.Orders.Add(order);
                db.Payments.Add(payment);
                db.PaymentEvents.Add(paymentEvent);
                db.BatchSeatReservations.Add(reservation);

                ctx.Orders.Add(order);
                ctx.Payments.Add(payment);
                ctx.Track("Orders", order.Id, true);
                ctx.Track("Payments", payment.Id, true);
                ctx.Track("PaymentEvents", paymentEvent.Id, true);
                ctx.Track("BatchSeatReservations", reservation.Id, true);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
