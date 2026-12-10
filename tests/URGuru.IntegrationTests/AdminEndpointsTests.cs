using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Admin;
using URGuru.Api.Classes;
using URGuru.Api.Demos;
using URGuru.Api.Discovery;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Api.Profiles;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Payouts.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class AdminEndpointsTests
{
    private static readonly Guid BiologyId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid BioSyllabusId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task<(Guid UserId, string Token)> CreateAdminAndLoginAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        string email = "admin1@example.test")
    {
        Guid userId;
        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                Email = email,
                UserName = email,
                FullName = "Platform Admin",
                EmailConfirmed = true,
                IsActive = true
            };
            Assert.True((await users.CreateAsync(user, "Valid!Pass123")).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, UserRoles.Admin)).Succeeded);
            userId = user.Id;
        }

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        return (userId, token.AccessToken);
    }

    private static async Task<(Guid TeacherProfileId, Guid UserId, string Token)> CreateTeacherAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        string email = "adm-teacher@example.test",
        string nic = "199012345678",
        bool alsoAdmin = false)
    {
        var reg = new RegisterTeacherRequest(email, "Valid!Pass123", "Teacher Applicant", nic, "Bio Teacher",
            new DateOnly(1990, 5, 2), "+94771234567", "Colombo");
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher", reg)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        Guid profileId;
        Guid userId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync(email);
            userId = user!.Id;
            if (alsoAdmin)
            {
                Assert.True((await users.AddToRoleAsync(user, UserRoles.Admin)).Succeeded);
            }
            profileId = await db.TeacherProfiles.Where(t => t.UserId == userId).Select(t => t.Id).SingleAsync();
        }

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        return (profileId, userId, token.AccessToken);
    }

    [Fact]
    public async Task All_admin_endpoints_reject_anonymous_and_non_admin_callers()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/admin/teachers/pending")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/admin/demos/pending")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/admin/payouts",
            new CreateManualPayoutRequest(Guid.NewGuid(), 1000m, "LKR", null, "Test", null))).StatusCode);

        await AuthFlowTests.RegisterAndVerify(client, host, "student-adm@example.test");
        var studentToken = await AuthFlowTests.Login(client, "student-adm@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/teachers/pending")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/api/v1/admin/users/{Guid.NewGuid()}/status",
            new ChangeUserStatusRequest("Suspend", "Test reason"))).StatusCode);
    }

    [Fact]
    public async Task Teacher_pending_verification_decision_and_self_review_guard_work_end_to_end()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (adminId, adminToken) = await CreateAdminAndLoginAsync(host, client);
        var (teacherId, _, selfAdminToken) = await CreateTeacherAsync(host, client, "self-admin-teacher@example.test", alsoAdmin: true);

        var submittedAt = DateTimeOffset.UtcNow.AddHours(-2);
        var docId = Guid.NewGuid();
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync(t => t.Id == teacherId);
            profile.ApplicationStage = "InterviewPassed";
            profile.ApplicationSubmittedAtUtc = submittedAt;
            profile.CurrentOccupation = "Lecturer";
            profile.ExperienceMonths = 36;
            profile.TeachingMedium = "English";
            db.TeacherApplicationSubjects.Add(new TeacherApplicationSubject { TeacherProfileId = teacherId, SubjectId = BiologyId });
            db.TeacherIdentityDocuments.Add(new TeacherIdentityDocument
            {
                Id = docId,
                TeacherProfileId = teacherId,
                DocumentType = "Application_NIC_Front",
                SecureStorageKey = "secret-storage-key-must-never-leak",
                ContentType = "image/png",
                FileSizeBytes = 1024
            });
            db.TeacherIdentityDocuments.Add(new TeacherIdentityDocument
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = teacherId,
                DocumentType = "Application_NIC_Back",
                SecureStorageKey = "secret-storage-key-2",
                ContentType = "image/png",
                FileSizeBytes = 1024
            });
            db.TeacherIdentityDocuments.Add(new TeacherIdentityDocument
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = teacherId,
                DocumentType = "Application_Face",
                SecureStorageKey = "secret-storage-key-3",
                ContentType = "image/png",
                FileSizeBytes = 1024
            });
            db.TeacherApplicationReviews.Add(new TeacherApplicationReview
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = teacherId,
                ReviewedByAdminId = adminId,
                Decision = "Prechecked",
                Reason = "Clear documents",
                ReviewedAtUtc = submittedAt.AddMinutes(10)
            });
            db.TeacherInterviews.Add(new TeacherInterview
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = teacherId,
                ScheduledByHrId = adminId,
                ScheduledAtUtc = submittedAt.AddMinutes(20),
                MeetLink = "https://meet.google.com/abc-defg-hij",
                Result = "Passed",
                Reason = "Matched NIC",
                ResultByHrId = adminId,
                ResultAtUtc = submittedAt.AddMinutes(30)
            });
            await db.SaveChangesAsync();
        }

        // MVP-13-001: pending queue hides NIC & storage keys
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var pendingResp = await client.GetAsync("/api/v1/admin/teachers/pending");
        Assert.Equal(HttpStatusCode.OK, pendingResp.StatusCode);
        var pendingBody = await pendingResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("199012345678", pendingBody);
        Assert.DoesNotContain("secret-storage-key", pendingBody);

        // MVP-13-002: verification evidence masks NIC and exposes protected image path, never raw storage key
        var detailResp = await client.GetAsync($"/api/v1/admin/teachers/{teacherId}/verification");
        Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
        var detailBody = await detailResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-storage-key", detailBody);
        Assert.DoesNotContain("199012345678", detailBody);
        var detail = JsonSerializer.Deserialize<TeacherVerificationEvidenceResponse>(detailBody,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(detail);
        Assert.Equal("********5678", detail!.MaskedNic);
        Assert.Contains(detail.Documents, d => d.SecureImagePath.EndsWith($"/images/{docId}"));

        // MVP-13-003: self-review is forbidden
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", selfAdminToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/v1/admin/teachers/{teacherId}/decision",
            new FinalDecisionRequest("Approve", "Self approval attempt"))).StatusCode);

        // MVP-13-003: authorized admin approves
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var decideResp = await client.PostAsJsonAsync($"/api/v1/admin/teachers/{teacherId}/decision",
            new FinalDecisionRequest("Approve", "All checks passed"));
        Assert.Equal(HttpStatusCode.OK, decideResp.StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var audit = await db.AuditLogs.SingleOrDefaultAsync(a =>
                a.EntityType == "TeacherProfile" &&
                a.EntityId == teacherId.ToString() &&
                a.ActionType == "AdminTeacherDecision:Approve");
            Assert.NotNull(audit);
            Assert.Equal(adminId, audit!.ActorUserId);
            Assert.False(string.IsNullOrWhiteSpace(audit.CorrelationId));
            Assert.Contains("All checks passed", audit.Description);
        }

        // Repeated approve fails safely with 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/admin/teachers/{teacherId}/decision",
            new FinalDecisionRequest("Approve", "Duplicate"))).StatusCode);
    }

    [Fact]
    public async Task Teacher_and_class_publication_controls_affect_public_discovery_immediately()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        var (_, adminToken) = await CreateAdminAndLoginAsync(host, client);
        var (teacherId, _, _) = await CreateTeacherAsync(host, client, "pub-teacher@example.test");

        Guid classId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            if (!await db.SyllabusVersions.AnyAsync(s => s.Id == BioSyllabusId))
            {
                db.SyllabusVersions.Add(new SyllabusVersion
                {
                    Id = BioSyllabusId, SubjectId = BiologyId, VersionName = "2019", EffectiveYear = 2019, IsCurrent = true
                });
            }
            var profile = await db.TeacherProfiles.SingleAsync(t => t.Id == teacherId);
            profile.VerificationStatus = VerificationStatus.Approved;
            profile.IsPublished = true;

            classId = Guid.NewGuid();
            db.ClassOfferings.Add(new ClassOffering
            {
                Id = classId, TeacherProfileId = teacherId, Title = "Bio Discovery Class",
                Description = "Full syllabus", Grade = 12, Medium = "English", Status = ClassStatus.Published
            });
            db.ClassSubjects.Add(new ClassSubject { ClassOfferingId = classId, SubjectId = BiologyId });
            await db.SaveChangesAsync();
        }

        // Visible in discovery initially
        var initialBrowse = await client.GetFromJsonAsync<Page<TeacherSummary>>("/api/v1/teachers");
        Assert.Contains(initialBrowse!.Items, t => t.Id == teacherId);

        // MVP-13-004: hide teacher -> immediately removed from public discovery and public class detail
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var hideTeacherResp = await client.PatchAsJsonAsync($"/api/v1/admin/teachers/{teacherId}/publication",
            new SetPublicationStatusRequest(false, "Profile temporarily hidden"));
        Assert.Equal(HttpStatusCode.OK, hideTeacherResp.StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        var afterHideBrowse = await client.GetFromJsonAsync<Page<TeacherSummary>>("/api/v1/teachers");
        Assert.DoesNotContain(afterHideBrowse!.Items, t => t.Id == teacherId);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/classes/{classId}")).StatusCode);

        // Republish teacher, then hide class via MVP-13-005
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/v1/admin/teachers/{teacherId}/publication",
            new SetPublicationStatusRequest(true, "Restored"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/v1/admin/classes/{classId}/publication",
            new SetPublicationStatusRequest(false, "Class hidden for review"))).StatusCode);

        client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/classes/{classId}")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var publication = $"/api/v1/admin/classes/{classId}/publication";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync(publication,
            new SetClassPublicationRequest(true, "Review missing tutor rate", 250))).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var offering = await db.ClassOfferings.SingleAsync(c => c.Id == classId);
            offering.ProposedHourlyRate = 250;
            await db.SaveChangesAsync();
        }

        var detail = await client.GetFromJsonAsync<AdminClassDetailResponse>($"/api/v1/admin/classes/{classId}");
        Assert.Equal(250, detail!.ProposedHourlyRate);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync(publication,
            new SetClassPublicationRequest(true, "Review stale tutor rate", 300))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync(publication,
            new SetClassPublicationRequest(true, "Review current tutor rate", 250))).StatusCode);
    }

    [Fact]
    public async Task Demo_moderation_and_batch_capacity_enforce_rules_and_audit()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        var (_, adminToken) = await CreateAdminAndLoginAsync(host, client);
        var (teacherId, _, _) = await CreateTeacherAsync(host, client, "demo-adm-teacher@example.test");

        Guid classId;
        Guid batchId;
        Guid readyDemoId = Guid.NewGuid();
        Guid uploadingDemoId = Guid.NewGuid();

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync(t => t.Id == teacherId);
            profile.VerificationStatus = VerificationStatus.Approved;

            classId = Guid.NewGuid();
            db.ClassOfferings.Add(new ClassOffering
            {
                Id = classId, TeacherProfileId = teacherId, Title = "Demo Class",
                Description = "Desc", Grade = 12, Medium = "English", Status = ClassStatus.Published
            });
            batchId = Guid.NewGuid();
            db.ClassBatches.Add(new ClassBatch
            {
                Id = batchId, ClassOfferingId = classId, BatchName = "B1", Capacity = 10,
                Status = BatchStatus.Ongoing, StartsOn = DateOnly.FromDateTime(DateTime.UtcNow),
                EndsOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30))
            });

            // 3 active enrollments
            for (var i = 0; i < 3; i++)
            {
                var su = new ApplicationUser { Id = Guid.NewGuid(), Email = $"s{i}@example.test", UserName = $"s{i}@example.test", EmailConfirmed = true };
                db.Users.Add(su);
                var sp = new StudentProfile { Id = Guid.NewGuid(), UserId = su.Id, Grade = 12, Medium = "English", StreamId = Guid.Parse("44444444-4444-4444-4444-444444444444") };
                db.StudentProfiles.Add(sp);
                db.Enrollments.Add(new Enrollment { Id = Guid.NewGuid(), BatchId = batchId, StudentId = sp.Id, Status = EnrollmentStatus.Active, AccessStartsAtUtc = DateTimeOffset.UtcNow });
            }

            db.DemoVideos.Add(new DemoVideo
            {
                Id = readyDemoId, TeacherProfileId = teacherId, ClassOfferingId = classId,
                Title = "Ready Demo", SecureStorageKey = "demos/secret-ready.mp4",
                ProcessingStatus = DemoVideoProcessingStatus.Ready, ModerationStatus = DemoVideoModerationStatus.Pending,
                RightsDeclared = true, RightsEvidence = "Original lecture"
            });
            db.DemoVideos.Add(new DemoVideo
            {
                Id = uploadingDemoId, TeacherProfileId = teacherId, ClassOfferingId = classId,
                Title = "Uploading Demo", SecureStorageKey = "demos/secret-uploading.mp4",
                ProcessingStatus = DemoVideoProcessingStatus.Uploading, ModerationStatus = DemoVideoModerationStatus.Pending,
                RightsDeclared = true, RightsEvidence = "Original lecture"
            });
            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // MVP-13-006: pending demos list excludes storage keys
        var pendingDemosResp = await client.GetAsync("/api/v1/admin/demos/pending");
        Assert.Equal(HttpStatusCode.OK, pendingDemosResp.StatusCode);
        var pendingDemosText = await pendingDemosResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-ready.mp4", pendingDemosText);

        // MVP-13-007: cannot approve Uploading demo
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/admin/demos/{uploadingDemoId}/decision",
            new DemoDecisionRequest("Approve", "Too early"))).StatusCode);

        // Approve Ready demo -> appears in public list
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/admin/demos/{readyDemoId}/decision",
            new DemoDecisionRequest("Approve", "Looks great"))).StatusCode);
        var publicDemos = await client.GetFromJsonAsync<IReadOnlyList<PublicDemoVideoDto>>($"/api/v1/classes/{classId}/demos");
        Assert.Single(publicDemos!);

        // MVP-13-008: capacity cannot go below 3 confirmed seats or above 20
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync($"/api/v1/admin/batches/{batchId}/capacity",
            new AdjustBatchCapacityRequest(2, "Too small"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync($"/api/v1/admin/batches/{batchId}/capacity",
            new AdjustBatchCapacityRequest(21, "Over limit"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/v1/admin/batches/{batchId}/capacity",
            new AdjustBatchCapacityRequest(5, "Adjusted to 5"))).StatusCode);
    }

    [Fact]
    public async Task Refunds_payouts_and_user_suspension_work_with_ledger_and_immediate_token_revocation()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        var (adminId, adminToken) = await CreateAdminAndLoginAsync(host, client);
        var (teacherId, teacherUserId, teacherToken) = await CreateTeacherAsync(host, client, "fin-teacher@example.test");

        Guid refundId = Guid.NewGuid();
        Guid orderId = Guid.NewGuid();
        Guid paymentId = Guid.NewGuid();
        Guid studentUserId;

        await AuthFlowTests.RegisterAndVerify(client, host, "fin-student@example.test");
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            studentUserId = await db.Users.Where(u => u.Email == "fin-student@example.test").Select(u => u.Id).SingleAsync();
            var sp = await db.StudentProfiles.SingleAsync(s => s.UserId == studentUserId);
            var pp = new PricingPolicy { Id = Guid.NewGuid(), HourlyRate = 1000m, CommissionPercentage = 20m, CreatedByAdminId = adminId };
            db.PricingPolicies.Add(pp);

            db.Orders.Add(new Order
            {
                Id = orderId, StudentId = sp.Id, BatchId = Guid.NewGuid(), PricingPolicyId = pp.Id,
                HourlyRateSnapshot = 1000m, BillableHoursSnapshot = 5m, Amount = 5000m, CurrencyCode = "LKR", Status = OrderStatus.Paid
            });
            db.Payments.Add(new Payment
            {
                Id = paymentId, OrderId = orderId, ProviderTransactionId = "TX_1", Amount = 5000m, CurrencyCode = "LKR", Status = PaymentStatus.Completed
            });
            db.Refunds.Add(new Refund
            {
                Id = refundId, OrderId = orderId, PaymentId = paymentId, RequestedByUserId = studentUserId,
                Reason = "Batch cancelled", Amount = 5000m, Status = RefundStatus.Requested
            });

            // Eligible earning for teacher (not linked to the refunded order)
            db.TeacherEarnings.Add(new TeacherEarning
            {
                Id = Guid.NewGuid(), TeacherProfileId = teacherId, BatchId = Guid.NewGuid(),
                EligibleCompletedHours = 10m, GrossAmount = 10000m, CommissionAmount = 2000m, NetAmount = 8000m,
                Status = TeacherEarningStatus.EligibleForPayout
            });
            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // MVP-13-009: Approve refund (does not mark Order/Payment refunded yet)
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/admin/refunds/{refundId}/decision",
            new RefundDecisionRequest("Approve", "Valid cancellation"))).StatusCode);

        // MVP-13-010: Record completion -> marks Processed, Order/Payment Refunded, writes balanced ledger entries
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/admin/refunds/{refundId}/record-completion",
            new RecordRefundCompletionRequest("BANK-REF-001", 5000m, "LKR", DateTimeOffset.UtcNow, "Transferred via bank"))).StatusCode);

        // Duplicate completion fails with 409 Conflict (no duplicate ledger entries)
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/admin/refunds/{refundId}/record-completion",
            new RecordRefundCompletionRequest("BANK-REF-002", 5000m, "LKR", DateTimeOffset.UtcNow, "Duplicate"))).StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var ledger = await db.FinancialLedgerEntries.Where(l => l.SourceType == "Refund" && l.SourceId == refundId).ToListAsync();
            Assert.Equal(2, ledger.Count);
            Assert.Equal(ledger.Sum(l => l.DebitAmount), ledger.Sum(l => l.CreditAmount));
        }

        // MVP-13-011: Payout exceeding eligible (8000) -> 409
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/admin/payouts",
            new CreateManualPayoutRequest(teacherId, 9000m, "LKR", "PAY-1", "Monthly payout", "idem-1"))).StatusCode);

        // Valid payout instruction -> 201 InstructionRecorded, ProcessedAtUtc stays null
        var payoutResp = await client.PostAsJsonAsync("/api/v1/admin/payouts",
            new CreateManualPayoutRequest(teacherId, 5000m, "LKR", "PAY-1", "Monthly payout", "idem-2"));
        Assert.Equal(HttpStatusCode.Created, payoutResp.StatusCode);
        var payoutDto = await payoutResp.Content.ReadFromJsonAsync<ManualPayoutResponse>();
        Assert.Equal("InstructionRecorded", payoutDto!.Status);

        // Idempotent retry returns 200 with same PayoutId
        var retryPayoutResp = await client.PostAsJsonAsync("/api/v1/admin/payouts",
            new CreateManualPayoutRequest(teacherId, 5000m, "LKR", "PAY-1", "Monthly payout", "idem-2"));
        Assert.Equal(HttpStatusCode.OK, retryPayoutResp.StatusCode);
        var retryDto = await retryPayoutResp.Content.ReadFromJsonAsync<ManualPayoutResponse>();
        Assert.Equal(payoutDto.PayoutId, retryDto!.PayoutId);

        // Mismatched payload with same idempotency key returns 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/admin/payouts",
            new CreateManualPayoutRequest(teacherId, 4500m, "LKR", "PAY-1", "Monthly payout", "idem-2"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/admin/payouts",
            new CreateManualPayoutRequest(teacherId, 5000m, "LKR", "PAY-DIFFERENT", "Monthly payout", "idem-2"))).StatusCode);

        // MVP-13-012: Cannot self-suspend or suspend last admin
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/api/v1/admin/users/{adminId}/status",
            new ChangeUserStatusRequest("Suspend", "Self"))).StatusCode);

        // Suspend teacher -> existing JWT is immediately denied on protected route
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/v1/admin/users/{teacherUserId}/status",
            new ChangeUserStatusRequest("Suspend", "Policy violation"))).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);

        // Reactivate teacher -> IsPublished remains false (not silently restored)
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync($"/api/v1/admin/users/{teacherUserId}/status",
            new ChangeUserStatusRequest("Reactivate", "Resolved"))).StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync(t => t.Id == teacherId);
            Assert.False(profile.IsPublished);
        }
    }

    [Fact]
    public async Task Partial_refund_is_rejected_and_does_not_mark_payment_or_order_refunded()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        var (adminId, adminToken) = await CreateAdminAndLoginAsync(host, client);

        Guid requestedPartialRefundId = Guid.NewGuid();
        Guid preApprovedPartialRefundId = Guid.NewGuid();
        Guid orderId = Guid.NewGuid();
        Guid paymentId = Guid.NewGuid();

        await AuthFlowTests.RegisterAndVerify(client, host, "partial-student@example.test");
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var studentUserId = await db.Users.Where(u => u.Email == "partial-student@example.test").Select(u => u.Id).SingleAsync();
            var sp = await db.StudentProfiles.SingleAsync(s => s.UserId == studentUserId);
            var pp = new PricingPolicy { Id = Guid.NewGuid(), HourlyRate = 100m, CommissionPercentage = 20m, CreatedByAdminId = adminId };
            db.PricingPolicies.Add(pp);

            db.Orders.Add(new Order
            {
                Id = orderId, StudentId = sp.Id, BatchId = Guid.NewGuid(), PricingPolicyId = pp.Id,
                HourlyRateSnapshot = 100m, BillableHoursSnapshot = 1m, Amount = 100m, CurrencyCode = "LKR", Status = OrderStatus.Paid
            });
            db.Payments.Add(new Payment
            {
                Id = paymentId, OrderId = orderId, ProviderTransactionId = "TX_PARTIAL", Amount = 100m, CurrencyCode = "LKR", Status = PaymentStatus.Completed
            });
            db.Refunds.Add(new Refund
            {
                Id = requestedPartialRefundId, OrderId = orderId, PaymentId = paymentId, RequestedByUserId = studentUserId,
                Reason = "Partial request", Amount = 50m, Status = RefundStatus.Requested
            });
            db.Refunds.Add(new Refund
            {
                Id = preApprovedPartialRefundId, OrderId = orderId, PaymentId = paymentId, RequestedByUserId = studentUserId,
                Reason = "Pre-approved partial", Amount = 50m, Status = RefundStatus.Approved
            });
            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // MVP-13-009 rejects partial refund approval
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(
            $"/api/v1/admin/refunds/{requestedPartialRefundId}/decision",
            new RefundDecisionRequest("Approve", "Approve partial"))).StatusCode);

        // MVP-13-009 allows rejecting a partial refund request with reason & audit
        var rejectPartialResp = await client.PostAsJsonAsync(
            $"/api/v1/admin/refunds/{requestedPartialRefundId}/decision",
            new RefundDecisionRequest("Reject", "Partial refunds are not supported"));
        Assert.Equal(HttpStatusCode.OK, rejectPartialResp.StatusCode);

        // MVP-13-010 rejects partial refund completion even if pre-approved
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(
            $"/api/v1/admin/refunds/{preApprovedPartialRefundId}/record-completion",
            new RecordRefundCompletionRequest("BANK-PARTIAL-1", 50m, "LKR", DateTimeOffset.UtcNow, "Partial completion"))).StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var rejectedRefund = await db.Refunds.SingleAsync(r => r.Id == requestedPartialRefundId);
            Assert.Equal(RefundStatus.Rejected, rejectedRefund.Status);
            Assert.True(await db.AuditLogs.AnyAsync(a =>
                a.EntityType == "Refund" &&
                a.EntityId == requestedPartialRefundId.ToString() &&
                a.ActionType == "AdminRefundRejected"));
            var payment = await db.Payments.SingleAsync(p => p.Id == paymentId);
            var order = await db.Orders.SingleAsync(o => o.Id == orderId);
            Assert.Equal(PaymentStatus.Completed, payment.Status);
            Assert.Equal(OrderStatus.Paid, order.Status);
        }
    }

    [Fact]
    public async Task OpenApi_contains_all_twelve_admin_operations()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var res = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        var paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/api/v1/admin/teachers/pending", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/teachers/{teacherId}/verification", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/teachers/{teacherId}/decision", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/teachers/{teacherId}/publication", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/classes/{classId}/publication", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/demos/pending", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/demos/{demoId}/decision", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/batches/{batchId}/capacity", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/refunds/{refundId}/decision", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/refunds/{refundId}/record-completion", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/payouts", out _));
        Assert.True(paths.TryGetProperty("/api/v1/admin/users/{userId}/status", out _));
    }

    [Fact]
    public async Task Supporting_admin_read_endpoints_enforce_admin_auth_and_return_safe_data()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        var (_, adminToken) = await CreateAdminAndLoginAsync(host, client);
        var (teacherId, teacherUserId, _) = await CreateTeacherAsync(host, client, "read-teacher@example.test");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/teachers")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/admin/teachers/{teacherId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/classes")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/refunds")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/payouts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/admin/teachers/{teacherId}/payout-eligibility")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/admin/users/{teacherUserId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/audit-logs")).StatusCode);
    }
}
