using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Classes;
using URGuru.Api.LiveSessions;
using URGuru.Api.Materials;
using URGuru.Api.Notifications;
using URGuru.Api.Payments;
using URGuru.Modules.Classes.Domain;
using Xunit;
using static URGuru.IntegrationTests.MvpTestKit;

namespace URGuru.IntegrationTests;

public sealed class CommerceLiveMaterialsFlowTests
{
    [Fact]
    public async Task Checkout_webhook_enrollment_live_materials_refund_end_to_end()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("chem-teacher@example.test");
        var (student, studentProfileId, _) = await kit.Student("s1@example.test");
        var (student2, _, _) = await kit.Student("s2@example.test");
        var (outsider, _, _) = await kit.Student("s3@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId, capacity: 2);
        var classId = await kit.Db(db => db.ClassBatches.Where(b => b.Id == batchId).Select(b => b.ClassOfferingId).SingleAsync());

        // No pricing policy yet -> checkout cannot price the batch.
        await Expect(await student.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId)),
            HttpStatusCode.Conflict);
        var policy = await Read<PricingPolicyResponse>(await admin.PostAsJsonAsync("/api/v1/admin/pricing-policies",
            new CreatePricingPolicyRequest(1500m, 20m, 20, null)), HttpStatusCode.Created);
        Assert.True(policy.IsActive);

        // Checkout: server price snapshot + seat hold; re-posting is idempotent.
        var order = await Read<OrderResponse>(await student.PostAsJsonAsync("/api/v1/checkout/orders",
            new CreateCheckoutOrderRequest(batchId)), HttpStatusCode.Created);
        Assert.Equal("Pending", order.Status);
        Assert.True(order.BillableHours > 0);
        Assert.Equal(1500m * order.BillableHours, order.Amount);
        var again = await Read<OrderResponse>(await student.PostAsJsonAsync("/api/v1/checkout/orders",
            new CreateCheckoutOrderRequest(batchId)), HttpStatusCode.OK);
        Assert.Equal(order.Id, again.Id);

        // Capacity 2: a second hold is allowed, the third student is turned away.
        await Read<OrderResponse>(await student2.PostAsJsonAsync("/api/v1/checkout/orders",
            new CreateCheckoutOrderRequest(batchId)), HttpStatusCode.Created);
        await Expect(await outsider.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId)),
            HttpStatusCode.Conflict);
        // Other students cannot read someone else's order.
        await Expect(await outsider.GetAsync($"/api/v1/checkout/orders/{order.Id}"), HttpStatusCode.NotFound);

        var initiation = await Read<InitiatePaymentResponse>(await student.PostAsync(
            $"/api/v1/payments/{order.Id}/initiate", null), HttpStatusCode.OK);
        Assert.Equal(order.Amount, initiation.Amount);

        // Webhook: unsigned rejected, signed applied once, replay ignored, wrong amount rejected.
        var evt = new { eventId = "evt-1", eventType = "payment.completed",
            providerTransactionId = initiation.ProviderTransactionId, amount = order.Amount, currencyCode = "LKR",
            status = "Completed" };
        var unsigned = kit.SignedPaymentWebhook(evt);
        unsigned.Headers.Remove("X-Payment-Signature");
        unsigned.Headers.Add("X-Payment-Signature", "deadbeef");
        await Expect(await kit.Anonymous.SendAsync(unsigned), HttpStatusCode.Unauthorized);
        Assert.Contains("processed", await (await kit.Anonymous.SendAsync(kit.SignedPaymentWebhook(evt))).Content.ReadAsStringAsync());
        Assert.Contains("duplicate", await (await kit.Anonymous.SendAsync(kit.SignedPaymentWebhook(evt))).Content.ReadAsStringAsync());

        var status = await Read<PaymentStatusResponse>(await student.GetAsync(
            $"/api/v1/payments/{initiation.PaymentId}/status"), HttpStatusCode.OK);
        Assert.Equal("Completed", status.Status);
        Assert.Equal("Paid", status.OrderStatus);
        Assert.True(status.EnrollmentActive);
        var receipt = await Read<ReceiptResponse>(await student.GetAsync(
            $"/api/v1/payments/{initiation.PaymentId}/receipt"), HttpStatusCode.OK);
        Assert.StartsWith("URG-", receipt.ReceiptNumber);
        var history = await Read<PagedResult<OrderResponse>>(await student.GetAsync("/api/v1/students/me/payments"),
            HttpStatusCode.OK);
        Assert.Single(history.Items);
        await Expect(await student.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId)),
            HttpStatusCode.Conflict); // already enrolled

        // Live class: schedule, list (entitled only), join window, host first, provider attendance events.
        var start = kit.Now.AddDays(2);
        var session = await Read<LiveSessionResponse>(await teacher.PostAsJsonAsync(
            $"/api/v1/teacher/batches/{batchId}/sessions",
            new CreateLiveSessionRequest("Alkanes", null, start, start.AddHours(2))), HttpStatusCode.Created);
        await Expect(await teacher.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new CreateLiveSessionRequest("Overlap", null, start.AddMinutes(30), start.AddHours(1))), HttpStatusCode.Conflict);
        var sessions = await Read<List<LiveSessionResponse>>(await student.GetAsync(
            $"/api/v1/batches/{batchId}/sessions"), HttpStatusCode.OK);
        Assert.Single(sessions);
        await Expect(await outsider.GetAsync($"/api/v1/batches/{batchId}/sessions"), HttpStatusCode.NotFound);
        await Expect(await student.PostAsync($"/api/v1/sessions/{session.Id}/join", null), HttpStatusCode.Conflict);
        kit.Host.Clock.Advance(start - kit.Now - TimeSpan.FromMinutes(5));
        await Expect(await student.PostAsync($"/api/v1/sessions/{session.Id}/join", null), HttpStatusCode.Conflict);
        var host = await Read<JoinLiveSessionResponse>(await teacher.PostAsync(
            $"/api/v1/sessions/{session.Id}/join", null), HttpStatusCode.OK);
        Assert.Equal("Host", host.Role);
        var attendee = await Read<JoinLiveSessionResponse>(await student.PostAsync(
            $"/api/v1/sessions/{session.Id}/join", null), HttpStatusCode.OK);
        Assert.Equal("Attendee", attendee.Role);
        Assert.NotEqual(host.Token, attendee.Token);
        await Expect(await outsider.PostAsync($"/api/v1/sessions/{session.Id}/join", null), HttpStatusCode.NotFound);

        var room = $"sbx-room-{session.Id:N}";
        var participant = $"s-{studentProfileId:N}";
        var joinedEvt = new { eventId = "l1", eventType = "participant_joined", roomId = room,
            participantId = participant, occurredAtUtc = start };
        Assert.Contains("processed", await (await kit.Anonymous.SendAsync(kit.SignedLiveEvent(joinedEvt))).Content.ReadAsStringAsync());
        Assert.Contains("ignored", await (await kit.Anonymous.SendAsync(kit.SignedLiveEvent(joinedEvt))).Content.ReadAsStringAsync());
        await kit.Anonymous.SendAsync(kit.SignedLiveEvent(new { eventId = "l2", eventType = "participant_left",
            roomId = room, participantId = participant, occurredAtUtc = start.AddMinutes(90) }));
        await kit.Anonymous.SendAsync(kit.SignedLiveEvent(new { eventId = "l3", eventType = "room_finished",
            roomId = room, participantId = (string?)null, occurredAtUtc = start.AddHours(2) }));
        var attendance = await Read<SessionAttendanceResponse>(await teacher.GetAsync(
            $"/api/v1/teacher/sessions/{session.Id}/attendance"), HttpStatusCode.OK);
        Assert.Equal("Completed", attendance.Status);
        var row = Assert.Single(attendance.Students);
        Assert.True(row.Attended);
        Assert.Equal(90 * 60, row.TotalDurationSeconds);
        await Expect(await student.GetAsync($"/api/v1/teacher/sessions/{session.Id}/attendance"), HttpStatusCode.Forbidden);

        // Materials: private PDF upload, entitled listing, signed download, withdrawal.
        using var form = new MultipartFormDataContent();
        var pdf = new ByteArrayContent("%PDF-1.4\n% test notes\n"u8.ToArray());
        pdf.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(pdf, "file", "alkanes.pdf");
        form.Add(new StringContent("Alkanes notes"), "title");
        var material = await Read<MaterialResponse>(await teacher.PostAsync(
            $"/api/v1/teacher/classes/{classId}/materials", form), HttpStatusCode.Created);
        using var bad = new MultipartFormDataContent();
        var fake = new ByteArrayContent("not a pdf"u8.ToArray());
        fake.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        bad.Add(fake, "file", "fake.pdf");
        bad.Add(new StringContent("Fake"), "title");
        await Expect(await teacher.PostAsync($"/api/v1/teacher/classes/{classId}/materials", bad), HttpStatusCode.BadRequest);
        Assert.Single(await Read<List<MaterialResponse>>(await student.GetAsync(
            $"/api/v1/classes/{classId}/materials"), HttpStatusCode.OK));
        await Expect(await outsider.GetAsync($"/api/v1/classes/{classId}/materials"), HttpStatusCode.NotFound);
        var link = await Read<MaterialDownloadResponse>(await student.GetAsync(
            $"/api/v1/materials/{material.Id}/download"), HttpStatusCode.OK);
        var file = await kit.Anonymous.GetAsync(link.Url);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.StartsWith("%PDF-", await file.Content.ReadAsStringAsync());
        await Expect(await kit.Anonymous.GetAsync($"/api/v1/materials/{material.Id}/file?token=forged"), HttpStatusCode.NotFound);
        await Read<MaterialResponse>(await teacher.PatchAsJsonAsync($"/api/v1/teacher/materials/{material.Id}/status",
            new UpdateMaterialStatusRequest("Withdrawn", "Replaced")), HttpStatusCode.OK);
        Assert.Empty(await Read<List<MaterialResponse>>(await student.GetAsync(
            $"/api/v1/classes/{classId}/materials"), HttpStatusCode.OK));
        await Expect(await teacher.PatchAsJsonAsync($"/api/v1/teacher/materials/{material.Id}/status",
            new UpdateMaterialStatusRequest("Active", null)), HttpStatusCode.Conflict);

        // Notifications: enrollment/session/material alerts arrive; only the owner can mark read.
        var unread = await Read<UnreadCountResponse>(await student.GetAsync("/api/v1/notifications/unread-count"),
            HttpStatusCode.OK);
        Assert.True(unread.UnreadCount >= 2);
        var feed = await Read<PagedResult<NotificationDto>>(await student.GetAsync("/api/v1/notifications"), HttpStatusCode.OK);
        var first = feed.Items[0];
        await Expect(await teacher.PatchAsync($"/api/v1/notifications/{first.Id}/read", null), HttpStatusCode.NotFound);
        Assert.True((await Read<NotificationDto>(await student.PatchAsync(
            $"/api/v1/notifications/{first.Id}/read", null), HttpStatusCode.OK)).IsRead);

        // Earnings accrue but are not payout-eligible until the batch is delivered.
        var earnings = await Read<EarningsSummaryResponse>(await teacher.GetAsync("/api/v1/teacher/me/earnings"),
            HttpStatusCode.OK);
        Assert.Equal(order.Amount * 0.8m, earnings.NetAmount);
        Assert.Equal(0m, earnings.AvailableBalance);
        Assert.Equal(2m, earnings.CompletedHours);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/payouts",
            new RecordPayoutRequest(teacherProfileId, 100m, "BANK-1", null, null)), HttpStatusCode.Conflict);

        // Refund: request -> admin approve -> record completion revokes access and reverses the ledger.
        var refund = await Read<RefundResponse>(await student.PostAsJsonAsync("/api/v1/refunds",
            new CreateRefundRequest(order.Id, "Cannot attend", null)), HttpStatusCode.Created);
        await Expect(await student.PostAsJsonAsync("/api/v1/refunds", new CreateRefundRequest(order.Id, "Again", null)),
            HttpStatusCode.Conflict);
        await Expect(await admin.PostAsJsonAsync($"/api/v1/admin/refunds/{refund.Id}/record-completion",
            new RecordRefundCompletionRequest("RF-1", refund.Amount, kit.Now)), HttpStatusCode.Conflict);
        await Read<RefundResponse>(await admin.PostAsJsonAsync($"/api/v1/admin/refunds/{refund.Id}/decision",
            new RefundDecisionRequest("Approve", "Policy window", null)), HttpStatusCode.OK);
        var done = await Read<RefundResponse>(await admin.PostAsJsonAsync(
            $"/api/v1/admin/refunds/{refund.Id}/record-completion",
            new RecordRefundCompletionRequest("RF-1", refund.Amount, kit.Now)), HttpStatusCode.OK);
        Assert.Equal("Processed", done.Status);
        Assert.Equal(EnrollmentStatus.Refunded, await kit.Db(db => db.Enrollments
            .Where(e => e.OrderId == order.Id).Select(e => e.Status).SingleAsync()));
        await Expect(await student.GetAsync($"/api/v1/batches/{batchId}/sessions"), HttpStatusCode.NotFound);

        var summary = await Read<FinanceSummaryResponse>(await admin.GetAsync("/api/v1/admin/finance/summary"),
            HttpStatusCode.OK);
        Assert.True(summary.LedgerBalanced);
        Assert.Equal(order.Amount, summary.PaymentsTotal);
        Assert.Equal(order.Amount, summary.RefundsProcessedTotal);
        Assert.Equal(0m, summary.OutstandingTeacherPayable);
        var ledger = await Read<PagedResult<LedgerEntryResponse>>(await admin.GetAsync("/api/v1/admin/finance/ledger"),
            HttpStatusCode.OK);
        Assert.Equal(ledger.Items.Sum(l => l.DebitAmount), ledger.Items.Sum(l => l.CreditAmount));
        await Expect(await student.GetAsync("/api/v1/admin/finance/summary"), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Payout_is_limited_to_eligible_balance_after_batch_completion()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("payout-teacher@example.test");
        var (student, _, _) = await kit.Student("payer@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.SeedPricingPolicy(adminId, 1000m, 25m);
        var order = await Read<OrderResponse>(await student.PostAsJsonAsync("/api/v1/checkout/orders",
            new CreateCheckoutOrderRequest(batchId)), HttpStatusCode.Created);
        var pay = await Read<InitiatePaymentResponse>(await student.PostAsync($"/api/v1/payments/{order.Id}/initiate", null),
            HttpStatusCode.OK);
        await kit.Anonymous.SendAsync(kit.SignedPaymentWebhook(new { eventId = "p-1", eventType = "payment",
            providerTransactionId = pay.ProviderTransactionId, amount = order.Amount, currencyCode = "LKR",
            status = "Completed" }));
        await kit.Db(async db => (await db.ClassBatches.SingleAsync(b => b.Id == batchId)).Status = BatchStatus.Completed);

        var balance = await Read<EarningsSummaryResponse>(await teacher.GetAsync("/api/v1/teacher/me/earnings"),
            HttpStatusCode.OK);
        Assert.Equal(order.Amount * 0.75m, balance.AvailableBalance);
        await Expect(await admin.PostAsJsonAsync("/api/v1/admin/payouts",
            new RecordPayoutRequest(teacherProfileId, balance.AvailableBalance + 1, "BANK-X", null, null)),
            HttpStatusCode.Conflict);
        var payout = await Read<PayoutResponse>(await admin.PostAsJsonAsync("/api/v1/admin/payouts",
            new RecordPayoutRequest(teacherProfileId, balance.AvailableBalance, "BANK-OK", null, "Nov payout")),
            HttpStatusCode.Created);
        Assert.Equal("Processed", payout.Status);
        var mine = await Read<PagedResult<PayoutResponse>>(await teacher.GetAsync("/api/v1/teacher/me/payouts"),
            HttpStatusCode.OK);
        Assert.Single(mine.Items);
        var after = await Read<EarningsSummaryResponse>(await teacher.GetAsync("/api/v1/teacher/me/earnings"),
            HttpStatusCode.OK);
        Assert.Equal(0m, after.AvailableBalance);
        var summary = await Read<FinanceSummaryResponse>(await admin.GetAsync("/api/v1/admin/finance/summary"),
            HttpStatusCode.OK);
        Assert.True(summary.LedgerBalanced);
        Assert.Equal(0m, summary.OutstandingTeacherPayable);
    }

    [Fact]
    public async Task Webhook_with_mismatched_amount_does_not_enroll()
    {
        using var kit = new MvpTestKit();
        var (_, adminId) = await kit.Admin();
        var (_, teacherProfileId, _) = await kit.ApprovedTeacher("mismatch-teacher@example.test");
        var (student, _, _) = await kit.Student("mismatch@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.SeedPricingPolicy(adminId);
        var order = await Read<OrderResponse>(await student.PostAsJsonAsync("/api/v1/checkout/orders",
            new CreateCheckoutOrderRequest(batchId)), HttpStatusCode.Created);
        var pay = await Read<InitiatePaymentResponse>(await student.PostAsync($"/api/v1/payments/{order.Id}/initiate", null),
            HttpStatusCode.OK);
        var response = await kit.Anonymous.SendAsync(kit.SignedPaymentWebhook(new { eventId = "m-1", eventType = "payment",
            providerTransactionId = pay.ProviderTransactionId, amount = 1m, currencyCode = "LKR", status = "Completed" }));
        Assert.Contains("rejected", await response.Content.ReadAsStringAsync());
        var status = await Read<PaymentStatusResponse>(await student.GetAsync($"/api/v1/payments/{pay.PaymentId}/status"),
            HttpStatusCode.OK);
        Assert.Equal("Pending", status.Status);
        Assert.False(status.EnrollmentActive);
    }
}
