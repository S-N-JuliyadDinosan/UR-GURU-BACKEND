using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using URGuru.Api.Admin;
using URGuru.Api.Classes;
using URGuru.Api.DemoSeeders;
using URGuru.Api.Payments;
using URGuru.Api.Persistence;
using URGuru.Api.Resources;
using URGuru.Api.Xact;
using URGuru.BuildingBlocks.Core;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class DemoSeederTests
{
    private static Action<IServiceCollection> ConfigureDemoPolicies() => services =>
    {
        services.PostConfigure<XactPolicyOptions>(o =>
        {
            o.PolicyVersion = "XACT-POLICY-2026.1";
            o.AllowedQuestionCounts = [5, 10, 15, 20, 30, 50];
            o.AllowedDurationMinutes = [15, 20, 30, 45, 60];
            o.MarksPerCorrect = 2.0m;
            o.NegativeMarksPerIncorrect = 0.5m;
            o.MaxAttemptsPerExam = 3;
            o.AllowUnlimitedAttempts = false;
            o.GracePeriodSeconds = 5;
            o.RevealPolicy = "ScoreAndExplanationsAfterSubmit";
            o.ExpireBehavior = "AutoSubmitSavedAnswers";
            o.AllowDifficultyFilter = true;
        });

        services.PostConfigure<CommercePolicyOptions>(p =>
        {
            p.SeatReservationMinutes = 15;
            p.CommissionPolicyApproved = true;
            p.EarningsImmediatelyEligibleForPayout = true;
            p.RefundPolicyApproved = true;
        });
    };

    [Fact]
    public async Task SeedAllAsync_populates_all_modules_is_idempotent_and_powers_student_teacher_admin_apis()
    {
        using var host = new AuthFlowTests.AuthHost(customizeServices: ConfigureDemoPolicies());
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        // Create an unrelated non-demo user before running seeder to prove safe isolation & reset
        Guid nonDemoUserId;
        using (var setupScope = host.Services.CreateScope())
        {
            var userManager = setupScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var nonDemo = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "unrelated.user@urguru.test",
                Email = "unrelated.user@urguru.test",
                FullName = "Existing Non-Demo User",
                EmailConfirmed = true,
                IsActive = true
            };
            Assert.True((await userManager.CreateAsync(nonDemo, "NonDemo@Pass123")).Succeeded);
            nonDemoUserId = nonDemo.Id;
        }

        // First complete run
        DemoSeedResult firstRun;
        using (var scope = host.Services.CreateScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<DemoDataSeeder>();
            firstRun = await seeder.SeedAllAsync();
        }

        Assert.Equal(0, firstRun.ExitCode);
        Assert.Equal(2, firstRun.TotalDemoCounts["Admins"]);
        Assert.Equal(10, firstRun.TotalDemoCounts["TeacherProfiles"]);
        Assert.Equal(50, firstRun.TotalDemoCounts["StudentProfiles"]);
        Assert.Equal(20, firstRun.TotalDemoCounts["ClassOfferings"]);
        Assert.Equal(30, firstRun.TotalDemoCounts["ClassBatches"]);
        Assert.Equal(10, firstRun.TotalDemoCounts["DemoVideos"]);
        Assert.Equal(100, firstRun.TotalDemoCounts["Enrollments"]);
        Assert.Equal(50, firstRun.TotalDemoCounts["LiveSessions"]);
        Assert.Equal(30, firstRun.TotalDemoCounts["LearningMaterials"]);
        Assert.Equal(100, firstRun.TotalDemoCounts["Payments"]);
        Assert.Equal(5, firstRun.TotalDemoCounts["Refunds"]);
        Assert.Equal(20, firstRun.TotalDemoCounts["XactPastPapers"]);
        Assert.Equal(300, firstRun.TotalDemoCounts["XactMcqs"]);
        Assert.Equal(15, firstRun.TotalDemoCounts["XactExams"]);
        Assert.Equal(20, firstRun.TotalDemoCounts["XactAssignments"]);
        Assert.Equal(150, firstRun.TotalDemoCounts["Notifications"]);
        Assert.Equal(50, firstRun.TotalDemoCounts["AuditLogs"]);

        // Second run must be strictly idempotent (zero newly created duplicate records)
        DemoSeedResult secondRun;
        using (var scope = host.Services.CreateScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<DemoDataSeeder>();
            secondRun = await seeder.SeedAllAsync();
        }

        Assert.Equal(0, secondRun.ExitCode);
        var nonZeroCreated = string.Join(", ", secondRun.CreatedCounts.Where(kv => kv.Value > 0).Select(kv => $"{kv.Key}={kv.Value}"));
        Assert.True(secondRun.CreatedCounts.Values.Sum() == 0, $"Expected 0 created records on second run, but got: {nonZeroCreated}");

        // 1. Verify Student Portal & Discovery Filters
        var browseAll = await client.GetAsync("/api/v1/teachers?hasDemo=true&medium=Tamil");
        Assert.Equal(HttpStatusCode.OK, browseAll.StatusCode);
        var browseJson = await browseAll.Content.ReadAsStringAsync();
        Assert.Contains("Aravindan", browseJson);

        var studentToken = await AuthFlowTests.Login(client, DemoSeedConstants.StudentDemoEmail, "Student@Demo123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);

        var enrollmentsResp = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, enrollmentsResp.StatusCode);
        var enrollmentsJson = await enrollmentsResp.Content.ReadAsStringAsync();
        Assert.Contains("Active", enrollmentsJson);

        var enrollPage = await enrollmentsResp.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(enrollPage);
        Assert.NotEmpty(enrollPage.Items);
        var activeEnrollments = enrollPage.Items.Where(e => e.Status == "Active" && e.IsAccessActive).ToList();
        Assert.NotEmpty(activeEnrollments);

        foreach (var activeEnrollment in activeEnrollments)
        {
            var materialsResp = await client.GetFromJsonAsync<List<MaterialDto>>($"/api/v1/classes/{activeEnrollment.Class.Id}/materials");
            Assert.NotNull(materialsResp);
            if (materialsResp.Count > 0)
            {
                var dlResp = await client.GetFromJsonAsync<MaterialDownloadResponse>($"/api/v1/materials/{materialsResp[0].Id}/download");
                Assert.NotNull(dlResp);
                var pdfRes = await client.GetAsync(dlResp.Url);
                Assert.Equal(HttpStatusCode.OK, pdfRes.StatusCode);
                Assert.Equal("application/pdf", pdfRes.Content.Headers.ContentType?.MediaType);
                break;
            }
        }

        // Verify New Student persona has 0 enrollments
        var newStudentToken = await AuthFlowTests.Login(client, DemoSeedConstants.StudentNewEmail, "Student@Demo123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newStudentToken.AccessToken);
        var newEnrollJson = await client.GetStringAsync("/api/v1/students/me/enrollments");
        Assert.DoesNotContain("Active", newEnrollJson);

        // Verify XACT Student scoring consistency & topic breakdown
        var xactStudentToken = await AuthFlowTests.Login(client, DemoSeedConstants.StudentXactEmail, "Student@Demo123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", xactStudentToken.AccessToken);
        var xactAttemptsResp = await client.GetAsync("/api/v1/xact/me/attempts?status=Submitted");
        Assert.Equal(HttpStatusCode.OK, xactAttemptsResp.StatusCode);
        var xactBody = await xactAttemptsResp.Content.ReadAsStringAsync();
        using (var attDoc = JsonDocument.Parse(xactBody))
        {
            var items = attDoc.RootElement.GetProperty("items");
            Assert.True(items.GetArrayLength() > 0);
            var attemptId = items[0].GetProperty("attemptId").GetGuid();
            var resultResp = await client.GetAsync($"/api/v1/xact/attempts/{attemptId}/result");
            Assert.Equal(HttpStatusCode.OK, resultResp.StatusCode);
            var resultJson = await resultResp.Content.ReadAsStringAsync();
            Assert.Contains("topicBreakdown", resultJson);
        }

        // 2. Verify Approved Teacher Portal & Pending Teacher RBAC
        var teacherToken = await AuthFlowTests.Login(client, DemoSeedConstants.TeacherDemoEmail, "Teacher@Demo123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);
        var teacherEarnings = await client.GetFromJsonAsync<TeacherEarningsSummaryResponse>("/api/v1/teacher/me/earnings");
        Assert.NotNull(teacherEarnings);
        Assert.True(teacherEarnings.VerifiedTuitionGmv > 0);
        Assert.True(teacherEarnings.RecordedCommissionAmount > 0);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/teacher/classes")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/xact/teacher/papers")).StatusCode);

        // Pending teacher logs in, cannot access ApprovedTeacher endpoints (ApprovedTeacher policy -> 403)
        var pendingToken = await AuthFlowTests.Login(client, DemoSeedConstants.TeacherPendingEmail, "Teacher@Demo123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", pendingToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/teacher/classes")).StatusCode);

        // 3. Verify Admin Portal, Balanced Ledger & RBAC
        var adminToken = await AuthFlowTests.Login(client, DemoSeedConstants.AdminDemoEmail, "Admin@Demo123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);

        var finSummary = await client.GetFromJsonAsync<AdminFinanceSummaryResponse>("/api/v1/admin/finance/summary");
        Assert.NotNull(finSummary);
        Assert.True(finSummary.GrossMerchandiseVolumeGmv > 0);
        Assert.True(finSummary.RecognizedPlatformCommissionRevenue > 0);

        var ledgerResp = await client.GetAsync("/api/v1/admin/finance/ledger?page=1&pageSize=100");
        Assert.Equal(HttpStatusCode.OK, ledgerResp.StatusCode);
        using (var ledgerDoc = JsonDocument.Parse(await ledgerResp.Content.ReadAsStringAsync()))
        {
            Assert.True(ledgerDoc.RootElement.GetProperty("isBalanced").GetBoolean());
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/teachers/pending")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/refunds")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/payouts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/audit-logs")).StatusCode);

        // 4. Verify Safe Reset refuses without confirmation, then cleans ONLY demo records while preserving unrelated user
        using (var resetScope = host.Services.CreateScope())
        {
            var seeder = resetScope.ServiceProvider.GetRequiredService<DemoDataSeeder>();
            var unconfirmed = await seeder.ResetDemoAsync(confirmed: false, allowCurrentDatabase: true);
            Assert.Equal(1, unconfirmed.ExitCode);

            var confirmed = await seeder.ResetDemoAsync(confirmed: true, allowCurrentDatabase: true);
            Assert.Equal(0, confirmed.ExitCode);
            Assert.True(confirmed.RemovedCount > 100);

            var db = resetScope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            Assert.NotNull(await db.Users.FindAsync(nonDemoUserId));
            Assert.Empty(await db.Enrollments.ToListAsync());
            Assert.Empty(await db.ClassOfferings.ToListAsync());
        }
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task DemoDataSeeder_refuses_execution_outside_Development(string environmentName)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        using var scope = host.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var seeder = new DemoDataSeeder(
            sp.GetRequiredService<URGuruDbContext>(),
            new StubHostEnvironment { EnvironmentName = environmentName },
            sp.GetRequiredService<IOptions<DemoSeedOptions>>(),
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<IPrivateStorageProvider>(),
            sp.GetRequiredService<AdminDemoSeeder>(),
            sp.GetRequiredService<TeacherDemoSeeder>(),
            sp.GetRequiredService<StudentDemoSeeder>(),
            sp.GetRequiredService<ClassDemoSeeder>(),
            sp.GetRequiredService<BatchDemoSeeder>(),
            sp.GetRequiredService<PaymentDemoSeeder>(),
            sp.GetRequiredService<EnrollmentDemoSeeder>(),
            sp.GetRequiredService<RefundDemoSeeder>(),
            sp.GetRequiredService<EarningsDemoSeeder>(),
            sp.GetRequiredService<PayoutDemoSeeder>(),
            sp.GetRequiredService<LiveSessionDemoSeeder>(),
            sp.GetRequiredService<AttendanceDemoSeeder>(),
            sp.GetRequiredService<ResourceDemoSeeder>(),
            sp.GetRequiredService<XactDemoSeeder>(),
            sp.GetRequiredService<AssignmentDemoSeeder>(),
            sp.GetRequiredService<NotificationDemoSeeder>(),
            sp.GetRequiredService<AuditDemoSeeder>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<DemoDataSeeder>>());

        var seedResult = await seeder.SeedAllAsync();
        Assert.Equal(1, seedResult.ExitCode);

        var statusResult = await seeder.GetStatusAsync();
        Assert.Equal(1, statusResult.ExitCode);

        var resetResult = await seeder.ResetDemoAsync(confirmed: true, allowCurrentDatabase: true);
        Assert.Equal(1, resetResult.ExitCode);
    }

    [Fact]
    public async Task Legacy_and_modular_cli_commands_work_and_remain_idempotent()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        await using var stdout = new StringWriter();
        await using var stderr = new StringWriter();

        Assert.Equal(0, await DemoSeedCli.RunAsync(host.Services, ["seed-teacher", "--reset-password"], stdout, stderr));
        Assert.Equal(0, await DemoSeedCli.RunAsync(host.Services, ["seed-student", "--reset-password"], stdout, stderr));
        Assert.Equal(0, await DemoSeedCli.RunAsync(host.Services, ["seed-xact"], stdout, stderr));
        Assert.Equal(0, await DemoSeedCli.RunAsync(host.Services, ["seed-payments"], stdout, stderr));
        Assert.Equal(0, await DemoSeedCli.RunAsync(host.Services, ["seed-demo-status"], stdout, stderr));

        Assert.Contains("TeacherProfiles:", stdout.ToString());

        var teacherToken = await AuthFlowTests.Login(client, DemoSeedConstants.TeacherDemoEmail, "Teacher@Demo123");
        Assert.False(string.IsNullOrWhiteSpace(teacherToken.AccessToken));

        var studentToken = await AuthFlowTests.Login(client, DemoSeedConstants.StudentDemoEmail, "Student@Demo123");
        Assert.False(string.IsNullOrWhiteSpace(studentToken.AccessToken));
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "URGuru.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
