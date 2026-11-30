using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Common;
using URGuru.Api.LiveSessions;
using URGuru.Api.Payments;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;
using static URGuru.IntegrationTests.MvpTestKit;

namespace URGuru.IntegrationTests;

public sealed class BackgroundJobsTests
{
    [Fact]
    public async Task Jobs_expire_unpaid_checkouts_send_reminders_once_and_retry_failed_emails()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("jobs-teacher@example.test");
        var (payer, _, _) = await kit.Student("jobs-payer@example.test");
        var (browser, _, _) = await kit.Student("jobs-browser@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.SeedPricingPolicy(adminId);

        // A paid enrollment (gets reminders) and an abandoned checkout (expires).
        var paid = await Read<OrderResponse>(await payer.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId)), HttpStatusCode.Created);
        var pay = await Read<InitiatePaymentResponse>(await payer.PostAsync($"/api/v1/payments/{paid.Id}/initiate", null), HttpStatusCode.OK);
        await kit.Anonymous.SendAsync(kit.SignedPaymentWebhook(new { eventId = "jobs-1", eventType = "payment",
            providerTransactionId = pay.ProviderTransactionId, amount = paid.Amount, currencyCode = "LKR", status = "Completed" }));
        var abandoned = await Read<OrderResponse>(await browser.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId)), HttpStatusCode.Created);

        var start = kit.Now.AddDays(2);
        await Read<LiveSessionResponse>(await teacher.PostAsJsonAsync($"/api/v1/teacher/batches/{batchId}/sessions",
            new CreateLiveSessionRequest("Equilibrium", null, start, start.AddHours(1))), HttpStatusCode.Created);

        // A failed interview email waiting for a retry.
        var applicantId = await kit.Db(db =>
        {
            var t = new TeacherProfile { Id = Guid.NewGuid(), UserId = adminId, NicNumber = "199012300123",
                ApplicationStage = "InterviewScheduled", VerificationStatus = VerificationStatus.Pending };
            db.TeacherProfiles.Add(t);
            db.TeacherInterviews.Add(new TeacherInterview { Id = Guid.NewGuid(), TeacherProfileId = t.Id, ScheduledByHrId = adminId,
                ScheduledAtUtc = start, MeetLink = "https://meet.google.com/abc-defg-hij", Result = "Scheduled", NotificationStatus = "Failed" });
            return Task.FromResult(t.Id);
        });

        kit.Host.Clock.Advance(TimeSpan.FromMinutes(20)); // past the 15-minute seat hold
        var first = await Read<BackgroundJobRun>(await admin.PostAsync("/api/v1/admin/system/run-jobs", null), HttpStatusCode.OK);
        Assert.Equal(1, first.ExpiredOrders);
        Assert.Equal(1, first.ReleasedSeatHolds);
        Assert.Equal(0, first.RemindersSent); // session is still 2 days away
        Assert.Equal(1, first.EmailsRetried);
        Assert.NotNull(kit.Host.Email.InterviewNotification);
        Assert.Equal(OrderStatus.Expired, await kit.Db(db => db.Orders.Where(o => o.Id == abandoned.Id).Select(o => o.Status).SingleAsync()));
        Assert.Equal(OrderStatus.Paid, await kit.Db(db => db.Orders.Where(o => o.Id == paid.Id).Select(o => o.Status).SingleAsync()));
        Assert.Equal("Sent", await kit.Db(db => db.TeacherInterviews.Where(i => i.TeacherProfileId == applicantId).Select(i => i.NotificationStatus).SingleAsync()));

        kit.Host.Clock.Advance(start - kit.Now - TimeSpan.FromMinutes(30)); // 30 minutes before the class
        var second = await Read<BackgroundJobRun>(await admin.PostAsync("/api/v1/admin/system/run-jobs", null), HttpStatusCode.OK);
        Assert.Equal(2, second.RemindersSent); // paying student + tutor, not the abandoned checkout
        var third = await Read<BackgroundJobRun>(await admin.PostAsync("/api/v1/admin/system/run-jobs", null), HttpStatusCode.OK);
        Assert.Equal(0, third.RemindersSent); // idempotent
        Assert.Equal(0, third.EmailsRetried);
        await Expect(await payer.PostAsync("/api/v1/admin/system/run-jobs", null), HttpStatusCode.Forbidden);
    }
}
