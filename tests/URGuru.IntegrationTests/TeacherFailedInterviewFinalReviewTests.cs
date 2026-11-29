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

public sealed class TeacherFailedInterviewFinalReviewTests
{
    [Theory]
    [InlineData("Reject", "Rejected")]
    [InlineData("MoreInformation", "FinalMoreInformation")]
    public async Task Failed_interview_can_be_rejected_or_sent_back_but_never_approved(
        string decision, string expectedStage)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        const string teacherEmail = "failed-interview-final@example.test";
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
            new RegisterTeacherRequest(teacherEmail, "Valid!Pass123", "Failed Interview Teacher",
                "bad-nic", null, new DateOnly(1990, 1, 1), "0712345678", "Colombo"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(teacherEmail, host.Email.VerificationToken!))).StatusCode);
        var teacherToken = await AuthFlowTests.Login(client, teacherEmail, "Valid!Pass123");
        Guid teacherId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync(t =>
                db.Users.Any(u => u.Id == t.UserId && u.Email == teacherEmail));
            teacherId = profile.Id;
            profile.CurrentOccupation = "Tutor";
            profile.ExperienceMonths = 12;
            profile.TeachingMedium = "Tamil";
            var streamId = Guid.NewGuid();
            var subjectId = Guid.NewGuid();
            db.Streams.Add(new URGuru.Modules.Catalog.Domain.Stream
                { Id = streamId, Code = "BIO", Name = "Biology" });
            db.Subjects.Add(new Subject { Id = subjectId, Code = "BIO", Name = "Biology" });
            db.StreamSubjects.Add(new StreamSubject { StreamId = streamId, SubjectId = subjectId });
            db.TeacherApplicationSubjects.Add(new TeacherApplicationSubject
                { TeacherProfileId = teacherId, SubjectId = subjectId });
            foreach (var slot in new[] { "NIC_Front", "NIC_Back", "Face" })
                db.TeacherIdentityDocuments.Add(new TeacherIdentityDocument
                {
                    Id = Guid.NewGuid(), TeacherProfileId = teacherId,
                    DocumentType = "Application_" + slot, ContentType = "image/png",
                    SecureStorageKey = $"teachers/{teacherId:N}/{slot}.png", FileSizeBytes = 100
                });
            await db.SaveChangesAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var (email, role) in new[]
            {
                ("failed-final-admin@example.test", UserRoles.Admin),
                ("failed-final-hr@example.test", UserRoles.Hr)
            })
            {
                var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email,
                    FullName = role + " Staff", EmailConfirmed = true, IsActive = true,
                    SecurityStamp = Guid.NewGuid().ToString() };
                Assert.True((await users.CreateAsync(user, "Staff!Pass123")).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
            }
        }
        void Auth(string token) => client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);
        Auth(teacherToken.AccessToken);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsync("/api/v1/teachers/me/application/submit", null)).StatusCode);
        var adminToken = await AuthFlowTests.Login(client, "failed-final-admin@example.test", "Staff!Pass123");
        var hrToken = await AuthFlowTests.Login(client, "failed-final-hr@example.test", "Staff!Pass123");
        var reviewPath = $"/api/v1/admin/teacher-applications/{teacherId}/final-review";
        var historyPath = $"/api/v1/admin/teacher-applications/{teacherId}/final-reviews";
        Auth(adminToken.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(
            $"/api/v1/admin/teacher-applications/{teacherId}/precheck",
            new PrecheckDecisionRequest("Prechecked", "Application evidence reviewed."))).StatusCode);
        Auth(hrToken.AccessToken);
        var interviewPath = $"/api/v1/hr/teacher-applications/{teacherId}/interviews";
        var scheduled = await client.PostAsJsonAsync(interviewPath,
            new ScheduleInterviewRequest(DateTimeOffset.UtcNow.AddDays(2),
                "https://meet.google.com/abc-defg-hij"));
        Assert.Equal(HttpStatusCode.Created, scheduled.StatusCode);
        var interview = (await scheduled.Content.ReadFromJsonAsync<StaffInterview>())!;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(
            $"{interviewPath}/{interview.Id}/outcome",
            new InterviewOutcomeRequest("Failed", "Identity evidence did not match."))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(historyPath)).StatusCode);
        Auth(adminToken.AccessToken);
        var queue = (await client.GetFromJsonAsync<FinalReviewItem[]>(
            "/api/v1/admin/teacher-applications/final-review"))!;
        Assert.Contains(queue, x => x.TeacherProfileId == teacherId &&
            x.Stage == "InterviewFailed" && x.NicCheckStatus == "InvalidFormat");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(reviewPath,
            new FinalDecisionRequest("Approve", "Failed interview cannot pass."))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(reviewPath,
            new FinalDecisionRequest(decision, ""))).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<FinalReviewHistory[]>(historyPath))!);
        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var teacher = (await users.FindByEmailAsync(teacherEmail))!;
            Assert.True((await users.AddToRoleAsync(teacher, UserRoles.Admin)).Succeeded);
        }
        var dualRoleToken = await AuthFlowTests.Login(client, teacherEmail, "Valid!Pass123");
        Auth(dualRoleToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(reviewPath,
            new FinalDecisionRequest(decision, "Self review"))).StatusCode);
        Auth(adminToken.AccessToken);
        const string reason = "HR outcome reviewed and recorded by admin.";
        var response = await client.PostAsJsonAsync(reviewPath,
            new FinalDecisionRequest(decision, reason));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal((teacherEmail, decision, reason), host.Email.FinalDecisionNotification);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(reviewPath,
            new FinalDecisionRequest(decision, "Repeated decision"))).StatusCode);
        var history = (await client.GetFromJsonAsync<FinalReviewHistory[]>(historyPath))!;
        Assert.Single(history);
        Assert.Equal(decision, history[0].Decision);
        Assert.Equal(reason, history[0].Reason);
        Assert.NotEqual(Guid.Empty, history[0].ReviewedByAdminId);
        Assert.Equal(TimeSpan.Zero, history[0].ReviewedAtUtc.Offset);
        Assert.Equal("Sent", history[0].NotificationStatus);
        Auth(teacherToken.AccessToken);
        var teacherStatus = (await client.GetFromJsonAsync<TeacherApplicationResponse>(
            "/api/v1/teachers/me/application/status"))!;
        Assert.Equal(expectedStage, teacherStatus.Stage);
        Assert.Equal(decision == "MoreInformation" ? reason : null, teacherStatus.InformationRequest);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync("/api/v1/teachers/me/application/final-reviews")).StatusCode);
        if (decision == "Reject")
        {
            Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(
                "/api/v1/teachers/me/application",
                new SaveTeacherApplicationRequest("Correction", null, null, null, null))).StatusCode);
            Auth(adminToken.AccessToken);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(reviewPath,
                new FinalDecisionRequest("Reopen", "Allow a corrected application."))).StatusCode);
            Auth(teacherToken.AccessToken);
        }
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(
            "/api/v1/teachers/me/application",
            new SaveTeacherApplicationRequest("Correction", null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsync("/api/v1/teachers/me/application/submit", null)).StatusCode);
    }
}
