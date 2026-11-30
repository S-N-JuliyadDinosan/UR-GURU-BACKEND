using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Classes;
using URGuru.Api.LiveSessions;
using URGuru.Api.Payments;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Payouts.Domain;
using Xunit;
using static URGuru.IntegrationTests.MvpTestKit;

namespace URGuru.IntegrationTests;

public sealed class BatchLifecycleTests
{
    [Fact]
    public async Task Completing_a_batch_makes_earnings_payable_and_cancels_future_sessions()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("life-teacher@example.test");
        var (student, _, _) = await kit.Student("life-student@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.SeedPricingPolicy(adminId, 1000m, 20m);
        var order = await Read<OrderResponse>(await student.PostAsJsonAsync("/api/v1/checkout/orders",
            new CreateCheckoutOrderRequest(batchId)), HttpStatusCode.Created);
        var pay = await Read<InitiatePaymentResponse>(await student.PostAsync($"/api/v1/payments/{order.Id}/initiate", null), HttpStatusCode.OK);
        await kit.Anonymous.SendAsync(kit.SignedPaymentWebhook(new { eventId = "life-1", eventType = "payment",
            providerTransactionId = pay.ProviderTransactionId, amount = order.Amount, currencyCode = "LKR", status = "Completed" }));
        var start = kit.Now.AddDays(3);
        var session = await Read<LiveSessionResponse>(await teacher.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new CreateLiveSessionRequest("Revision", null, start, start.AddHours(2))), HttpStatusCode.Created);

        // Tutor cannot complete before the end date; admin override needs a proper reason.
        await Expect(await teacher.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/complete",
            new BatchStatusRequest("Completed", "Finished early")), HttpStatusCode.Conflict);
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/batches/{batchId}/status",
            new BatchStatusRequest("Completed", "short")), HttpStatusCode.BadRequest);
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/batches/{batchId}/status",
            new BatchStatusRequest("Cancelled", "Use the tutor flow for this")), HttpStatusCode.BadRequest);

        Assert.Equal(0m, (await Read<EarningsSummaryResponse>(await teacher.GetAsync("/api/v1/teacher/me/earnings"), HttpStatusCode.OK)).AvailableBalance);
        var done = await Read<BatchStatusResponse>(await admin.PatchAsJsonAsync($"/api/v1/admin/batches/{batchId}/status",
            new BatchStatusRequest("Completed", "All sessions delivered for testing")), HttpStatusCode.OK);
        Assert.Equal("Completed", done.Status);
        Assert.Equal(1, done.CancelledFutureSessions);
        Assert.Equal(1, done.EarningsMadeEligible);
        Assert.Equal(LiveSessionStatus.Cancelled, await kit.Db(db => db.LiveSessions.Where(s => s.Id == session.Id).Select(s => s.Status).SingleAsync()));
        Assert.Equal(TeacherEarningStatus.EligibleForPayout, await kit.Db(db => db.TeacherEarnings.Select(e => e.Status).SingleAsync()));

        // Payouts are now possible.
        var balances = await Read<List<TutorBalanceRow>>(await admin.GetAsync("/api/v1/admin/payouts/balances"), HttpStatusCode.OK);
        var row = Assert.Single(balances);
        Assert.Equal(order.Amount * 0.8m, row.AvailableBalance);
        await Read<PayoutResponse>(await admin.PostAsJsonAsync("/api/v1/admin/payouts",
            new RecordPayoutRequest(teacherProfileId, row.AvailableBalance, "BANK-LIFE-1", null, null)), HttpStatusCode.Created);

        // Completed is final.
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/batches/{batchId}/status",
            new BatchStatusRequest("Ongoing", "Reopen the batch please")), HttpStatusCode.Conflict);
        Assert.True(await kit.Db(db => db.AuditLogs.AnyAsync(a => a.ActionType == "BatchCompleted" && a.EntityId == batchId.ToString())));
    }

    [Fact]
    public async Task Draft_batch_needs_a_schedule_and_the_sweep_follows_batch_dates()
    {
        using var kit = new MvpTestKit();
        var (admin, _) = await kit.Admin();
        var (_, teacherProfileId, _) = await kit.ApprovedTeacher("sweep-teacher@example.test");
        var (classId, scheduledBatchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        var draftId = await kit.Db(db =>
        {
            var today = DateOnly.FromDateTime(kit.Now.UtcDateTime);
            var draft = new ClassBatch { Id = Guid.NewGuid(), ClassOfferingId = classId, BatchName = "Empty draft", Capacity = 10,
                Status = BatchStatus.Draft, StartsOn = today.AddDays(1), EndsOn = today.AddDays(10) };
            db.ClassBatches.Add(draft);
            return Task.FromResult(draft.Id);
        });
        await Expect(await admin.PatchAsJsonAsync($"/api/v1/admin/batches/{draftId}/status",
            new BatchStatusRequest("Scheduled", "Ready for enrolment now")), HttpStatusCode.Conflict); // no schedule

        // Starts tomorrow, ends in ~4 weeks: sweep starts it after the start date and completes it after the end date.
        using (var scope = kit.Host.Services.CreateScope())
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<BatchLifecycleService>().SweepAsync(CancellationToken.None));
        kit.Host.Clock.Advance(TimeSpan.FromDays(2));
        using (var scope = kit.Host.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BatchLifecycleService>().SweepAsync(CancellationToken.None);
        Assert.Equal(BatchStatus.Ongoing, await kit.Db(db => db.ClassBatches.Where(b => b.Id == scheduledBatchId).Select(b => b.Status).SingleAsync()));
        kit.Host.Clock.Advance(TimeSpan.FromDays(40));
        using (var scope = kit.Host.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<BatchLifecycleService>().SweepAsync(CancellationToken.None);
        Assert.Equal(BatchStatus.Completed, await kit.Db(db => db.ClassBatches.Where(b => b.Id == scheduledBatchId).Select(b => b.Status).SingleAsync()));
        Assert.Equal(BatchStatus.Draft, await kit.Db(db => db.ClassBatches.Where(b => b.Id == draftId).Select(b => b.Status).SingleAsync()));
    }
}
