using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Api.Profiles;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class TeacherFinalReviewTests
{
    [Fact]
    public async Task Final_review_requires_evidence_and_preserves_correction_rejection_and_reopening_history()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        const string address = "final-teacher@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher", new RegisterTeacherRequest(
            address, "Valid!Pass123", "Final Teacher", "bad-nic", null,
            new DateOnly(1990, 1, 1), "0712345678", "Colombo"));
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(address, host.Email.VerificationToken!));
        var teacherToken = await AuthFlowTests.Login(client, address, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/teacher/classes")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync("/api/v1/teachers/me/application/status")).StatusCode);
        Guid teacherId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync(t =>
                db.Users.Any(u => u.Id == t.UserId && u.Email == address));
            teacherId = profile.Id;
            profile.CurrentOccupation = "Tutor";
            profile.ExperienceMonths = 24;
            profile.TeachingMedium = "Tamil";
            var stream = Guid.NewGuid();
            var subject = Guid.NewGuid();
            db.Streams.Add(new URGuru.Modules.Catalog.Domain.Stream { Id = stream, Code = "BIO", Name = "Biology" });
            db.Subjects.Add(new Subject { Id = subject, Code = "BIO", Name = "Biology" });
            db.StreamSubjects.Add(new StreamSubject { StreamId = stream, SubjectId = subject });
            db.TeacherApplicationSubjects.Add(new TeacherApplicationSubject
                { TeacherProfileId = teacherId, SubjectId = subject });
            foreach (var (slot, format, extension) in new[]
            {
                ("NIC_Front", "image/jpeg", "jpg"),
                ("NIC_Back", "image/jpeg", "jpg"),
                ("Face", "image/png", "png")
            })
                db.TeacherIdentityDocuments.Add(new TeacherIdentityDocument
                {
                    Id = Guid.NewGuid(), TeacherProfileId = teacherId,
                    DocumentType = "Application_" + slot, ContentType = format,
                    SecureStorageKey = $"teachers/{teacherId:N}/{slot}.{extension}", FileSizeBytes = 100
                });
            await db.SaveChangesAsync();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var (email, role) in new[]
            {
                ("final-admin@example.test", UserRoles.Admin), ("final-hr@example.test", UserRoles.Hr)
            })
            {
                var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email,
                    FullName = role + " Staff", EmailConfirmed = true, IsActive = true,
                    SecurityStamp = Guid.NewGuid().ToString() };
                Assert.True((await manager.CreateAsync(user, "Staff!Pass123")).Succeeded);
                Assert.True((await manager.AddToRoleAsync(user, role)).Succeeded);
            }
        }
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsync("/api/v1/teachers/me/application/submit", null)).StatusCode);
        var adminToken = await AuthFlowTests.Login(client, "final-admin@example.test", "Staff!Pass123");
        var hrToken = await AuthFlowTests.Login(client, "final-hr@example.test", "Staff!Pass123");
        var reviewPath = $"/api/v1/admin/teacher-applications/{teacherId}/final-review";
        var reviewsPath = $"/api/v1/admin/teacher-applications/{teacherId}/final-reviews";
        void Auth(string token) => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        async Task<HttpStatusCode> Decide(string decision, string reason) =>
            (await client.PostAsJsonAsync(reviewPath, new FinalDecisionRequest(decision, reason))).StatusCode;
        async Task Precheck()
        {
            Auth(adminToken.AccessToken);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(
                $"/api/v1/admin/teacher-applications/{teacherId}/precheck",
                new PrecheckDecisionRequest("Prechecked", "Reviewed NIC warning and images."))).StatusCode);
        }
        async Task PassInterview()
        {
            Auth(hrToken.AccessToken);
            var created = await client.PostAsJsonAsync(
                $"/api/v1/hr/teacher-applications/{teacherId}/interviews",
                new ScheduleInterviewRequest(DateTimeOffset.UtcNow.AddDays(4),
                    "https://meet.google.com/abc-defg-hij"));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var interview = (await created.Content.ReadFromJsonAsync<StaffInterview>())!;
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(
                $"/api/v1/hr/teacher-applications/{teacherId}/interviews/{interview.Id}/outcome",
                new InterviewOutcomeRequest("Passed", "Identity checked on call."))).StatusCode);
        }
        Auth(hrToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(reviewsPath)).StatusCode);
        Auth(teacherToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(reviewsPath)).StatusCode);
        Auth(adminToken.AccessToken);
        Assert.Equal(HttpStatusCode.Conflict, await Decide("Approve", "Too early"));
        await Precheck();
        Assert.Equal(HttpStatusCode.Conflict, await Decide("Approve", "No interview"));
        await PassInterview();
        Auth(adminToken.AccessToken);
        var queue = (await client.GetFromJsonAsync<FinalReviewItem[]>(
            "/api/v1/admin/teacher-applications/final-review"))!;
        Assert.Contains(queue, x => x.TeacherProfileId == teacherId && x.NicCheckStatus == "InvalidFormat");
        Assert.Equal(HttpStatusCode.BadRequest, await Decide("Approve", ""));
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == address);
            user.EmailConfirmed = false;
            await db.SaveChangesAsync();
            Assert.Equal(HttpStatusCode.Conflict, await Decide("Approve", "Email is unverified"));
            user.EmailConfirmed = true;
            var doc = await db.TeacherIdentityDocuments.FirstAsync(x =>
                x.TeacherProfileId == teacherId && x.DocumentType == "Application_Face");
            db.TeacherIdentityDocuments.Remove(doc);
            await db.SaveChangesAsync();
            Assert.Equal(HttpStatusCode.Conflict, await Decide("Approve", "Image is missing"));
            db.TeacherIdentityDocuments.Add(new TeacherIdentityDocument
            {
                Id = Guid.NewGuid(), TeacherProfileId = teacherId,
                DocumentType = "Application_Face", ContentType = "image/png",
                SecureStorageKey = $"teachers/{teacherId:N}/Face-replacement.png", FileSizeBytes = 100
            });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.OK, await Decide("MoreInformation", "Correct occupation details."));
        Assert.Equal((address, "MoreInformation", "Correct occupation details."), host.Email.FinalDecisionNotification);
        Assert.Equal(HttpStatusCode.Conflict, await Decide("Approve", "Repeat"));
        Auth(teacherToken.AccessToken);
        Assert.Equal("FinalMoreInformation", (await client.GetFromJsonAsync<TeacherApplicationResponse>(
            "/api/v1/teachers/me/application/status"))!.Stage);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/teachers/me/application",
            new SaveTeacherApplicationRequest("Senior tutor", null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/v1/teachers/me/application/submit", null)).StatusCode);
        Auth(adminToken.AccessToken);
        Assert.Equal(HttpStatusCode.Conflict, await Decide("Approve", "Previous reviews are stale"));
        await Precheck();
        await PassInterview();
        Auth(adminToken.AccessToken);
        host.Email.FailFinalDecisionDelivery = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await Decide("Reject", "Evidence remains insufficient."));
        var history = (await client.GetFromJsonAsync<FinalReviewHistory[]>(reviewsPath))!;
        Assert.Equal(2, history.Length);
        Assert.Equal("Failed", history[1].NotificationStatus);
        Assert.Equal(HttpStatusCode.Conflict, await Decide("Reject", "Repeat"));
        host.Email.FailFinalDecisionDelivery = false;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(
            $"{reviewsPath}/{history[1].Id}/retry-notification", null)).StatusCode);
        Auth(teacherToken.AccessToken);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync("/api/v1/teachers/me/application",
            new SaveTeacherApplicationRequest("Blocked", null, null, null, null))).StatusCode);
        Auth(adminToken.AccessToken);
        Assert.Equal(HttpStatusCode.OK, await Decide("Reopen", "Allow corrected evidence and new review."));
        Assert.Equal(HttpStatusCode.Conflict, await Decide("Reopen", "Repeated reopening"));
        Auth(teacherToken.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/teachers/me/application",
            new SaveTeacherApplicationRequest("Corrected tutor", null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/v1/teachers/me/application/submit", null)).StatusCode);
        await Precheck();
        await PassInterview();
        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var teacher = (await users.FindByEmailAsync(address))!;
            Assert.True((await users.AddToRoleAsync(teacher, UserRoles.Admin)).Succeeded);
        }
        var dualRoleToken = await AuthFlowTests.Login(client, address, "Valid!Pass123");
        Auth(dualRoleToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, await Decide("Approve", "Self approval"));
        Auth(adminToken.AccessToken);
        Assert.Equal(HttpStatusCode.OK, await Decide("Approve", "NIC warning reviewed; physical identity matched."));
        Assert.Equal(HttpStatusCode.Conflict, await Decide("Approve", "Repeated approval"));
        Assert.Equal((address, "Approve", "NIC warning reviewed; physical identity matched."),
            host.Email.FinalDecisionNotification);
        history = (await client.GetFromJsonAsync<FinalReviewHistory[]>(reviewsPath))!;
        Assert.Equal(new[] { "MoreInformation", "Reject", "Reopen", "Approve" },
            history.Select(x => x.Decision));
        Assert.All(history, x => Assert.True(x.ReviewedAtUtc.Offset == TimeSpan.Zero &&
            x.ReviewedByAdminId != Guid.Empty && !string.IsNullOrWhiteSpace(x.Reason)));
        Auth(teacherToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/teacher/classes")).StatusCode);
        var approvedToken = await AuthFlowTests.Login(client, address, "Valid!Pass123");
        Auth(approvedToken.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/teacher/classes")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync("/api/v1/teachers/me/application/final-reviews")).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == address);
            user.IsActive = false;
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/teacher/classes")).StatusCode);
    }
}
