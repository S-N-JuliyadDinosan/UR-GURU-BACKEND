using System.Net;
using System.Net.Http.Json;
using URGuru.Api.Admin;
using URGuru.Api.Classes;
using URGuru.Api.Community;
using URGuru.Api.Payments;
using URGuru.Api.Support;
using Xunit;
using static URGuru.IntegrationTests.MvpTestKit;

namespace URGuru.IntegrationTests;

/// <summary>Search + counter endpoints used by the admin operations screens.</summary>
public sealed class AdminOperationsListTests
{
    [Fact]
    public async Task Operations_lists_support_search_and_expose_counters()
    {
        using var kit = new MvpTestKit();
        var (admin, adminId) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("ops-teacher@example.test");
        var (student, studentId, _) = await kit.Student("ops-student@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.SeedPricingPolicy(adminId);

        // Payment + refund request.
        var order = await Read<OrderResponse>(await student.PostAsJsonAsync("/api/v1/checkout/orders",
            new CreateCheckoutOrderRequest(batchId)), HttpStatusCode.Created);
        var pay = await Read<InitiatePaymentResponse>(await student.PostAsync($"/api/v1/payments/{order.Id}/initiate", null), HttpStatusCode.OK);
        await kit.Anonymous.SendAsync(kit.SignedPaymentWebhook(new { eventId = "ops-1", eventType = "payment",
            providerTransactionId = pay.ProviderTransactionId, amount = order.Amount, currencyCode = "LKR", status = "Completed" }));
        await Read<RefundResponse>(await student.PostAsJsonAsync("/api/v1/refunds",
            new CreateRefundRequest(order.Id, "Timetable clash with school exams", null)), HttpStatusCode.Created);

        var payments = await Read<PaymentStatsResponse>(await admin.GetAsync("/api/v1/admin/payments/stats"), HttpStatusCode.OK);
        Assert.Equal(1, payments.Completed);
        Assert.Equal(order.Amount, payments.CompletedAmount);
        Assert.Single((await Read<PagedResult<AdminPaymentRow>>(await admin.GetAsync("/api/v1/admin/payments?search=Chemistry"), HttpStatusCode.OK)).Items);
        Assert.Empty((await Read<PagedResult<AdminPaymentRow>>(await admin.GetAsync("/api/v1/admin/payments?search=nomatch"), HttpStatusCode.OK)).Items);

        var refunds = await Read<RefundStatsResponse>(await admin.GetAsync("/api/v1/admin/refunds/stats"), HttpStatusCode.OK);
        Assert.Equal(1, refunds.Requested);
        Assert.Equal(order.Amount, refunds.OpenAmount);
        Assert.Single((await Read<PagedResult<AdminRefundRow>>(await admin.GetAsync("/api/v1/admin/refunds?search=Timetable"), HttpStatusCode.OK)).Items);

        var payouts = await Read<PayoutStatsResponse>(await admin.GetAsync("/api/v1/admin/payouts/stats"), HttpStatusCode.OK);
        Assert.Equal(0, payouts.TutorsWithBalance); // batch not completed yet
        Assert.Empty(await Read<List<TutorBalanceRow>>(await admin.GetAsync("/api/v1/admin/payouts/balances"), HttpStatusCode.OK));

        // Support cases.
        await student.PostAsJsonAsync("/api/v1/support/cases", new CreateSupportCaseRequest("Safeguarding", "Unwanted messages", "Details"));
        await student.PostAsJsonAsync("/api/v1/support/cases", new CreateSupportCaseRequest("HelpRequest", "PDF will not open", "Details"));
        var support = await Read<SupportStatsResponse>(await admin.GetAsync("/api/v1/admin/support/cases/stats"), HttpStatusCode.OK);
        Assert.Equal(2, support.Open);
        Assert.Equal(1, support.SafeguardingOpen);
        Assert.Equal("PDF will not open", Assert.Single((await Read<PagedResult<AdminSupportCaseRow>>(
            await admin.GetAsync("/api/v1/admin/support/cases?search=PDF"), HttpStatusCode.OK)).Items).Subject);

        // Community report.
        var post = await Read<ForumPostDto>(await student.PostAsJsonAsync("/api/v1/community/posts",
            new CreatePostRequest(ChemistryId, "Selling answers", "Cheap answers")), HttpStatusCode.Created);
        await teacher.PostAsJsonAsync("/api/v1/community/reports", new ReportContentRequest(post.Id, null, "Academic dishonesty"));
        Assert.Equal(1, (await Read<ReportStatsResponse>(await admin.GetAsync("/api/v1/admin/community/reports/stats"), HttpStatusCode.OK)).Pending);
        Assert.Single((await Read<PagedResult<AdminForumReportRow>>(await admin.GetAsync("/api/v1/admin/community/reports?search=dishonesty"),
            HttpStatusCode.OK)).Items);

        // Guardians accept the generic "status" filter.
        await admin.PostAsJsonAsync($"/api/v1/admin/students/{studentId}/guardians",
            new SaveGuardianRequest("Mr Perera", "Father", "+94 77 111 2222", null, null, true, null));
        Assert.Equal(1, (await Read<GuardianStatsResponse>(await admin.GetAsync("/api/v1/admin/guardians/stats"), HttpStatusCode.OK)).ConsentNotRecorded);
        Assert.Single((await Read<PagedResult<AdminGuardianRow>>(await admin.GetAsync("/api/v1/admin/guardians?status=NotRecorded"), HttpStatusCode.OK)).Items);
        Assert.Empty((await Read<PagedResult<AdminGuardianRow>>(await admin.GetAsync("/api/v1/admin/guardians?status=Granted"), HttpStatusCode.OK)).Items);

        // Audit logs: search, record-type filter via "status", counters.
        var audit = await Read<AuditStatsResponse>(await admin.GetAsync("/api/v1/admin/audit-logs/stats"), HttpStatusCode.OK);
        Assert.True(audit.Total > 0);
        Assert.Contains("Refund", audit.EntityTypes);
        Assert.All((await Read<PagedResult<AuditLogRow>>(await admin.GetAsync("/api/v1/admin/audit-logs?status=Refund"), HttpStatusCode.OK)).Items,
            a => Assert.Equal("Refund", a.EntityType));

        // Dashboard extras + system status.
        var dash = await Read<AdminDashboardResponse>(await admin.GetAsync("/api/v1/admin/dashboard/summary"), HttpStatusCode.OK);
        Assert.Equal(6, dash.EnrollmentTrend!.Count);
        Assert.Equal(1, dash.EnrollmentTrend.Sum(m => m.Count));
        Assert.Single(dash.LatestRefunds!);
        Assert.NotEmpty(dash.RecentActivity!);
        var status = await Read<SystemStatusResponse>(await admin.GetAsync("/api/v1/admin/system/status"), HttpStatusCode.OK);
        Assert.Equal("Sandbox", status.PaymentGateway);
        await Expect(await student.GetAsync("/api/v1/admin/system/status"), HttpStatusCode.Forbidden);
    }
}
