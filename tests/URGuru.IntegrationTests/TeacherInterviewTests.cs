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
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class TeacherInterviewTests
{
    [Theory]
    [InlineData(UserRoles.Admin, "interview-admin@example.test")]
    [InlineData(UserRoles.Hr, "interview-hr@example.test")]
    public async Task Staff_schedules_reschedules_records_outcomes_and_restricts_meet_link(
        string interviewRole, string interviewerEmail)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        const string teacherEmail = "interview-teacher@example.test";
        await client.PostAsJsonAsync("/api/v1/auth/register/teacher", new RegisterTeacherRequest(
            teacherEmail, "Valid!Pass123", "Interview Teacher", "bad-nic", null,
            new DateOnly(1990, 1, 1), "0712345678", "Colombo"));
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(teacherEmail, host.Email.VerificationToken!));
        var teacherToken = await AuthFlowTests.Login(client, teacherEmail, "Valid!Pass123");
        Guid teacherId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var teacher = await db.TeacherProfiles.SingleAsync(t =>
                db.Users.Any(u => u.Id == t.UserId && u.Email == teacherEmail));
            teacherId = teacher.Id;
            teacher.ApplicationStage = "Submitted";
            teacher.ApplicationSubmittedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            async Task Staff(string email, string role)
            {
                var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email,
                    FullName = role + " Staff", EmailConfirmed = true, IsActive = true,
                    SecurityStamp = Guid.NewGuid().ToString() };
                Assert.True((await users.CreateAsync(user, "Staff!Pass123")).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
            }
            await Staff("interview-admin@example.test", UserRoles.Admin);
            if (interviewRole == UserRoles.Hr) await Staff(interviewerEmail, interviewRole);
        }
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync("/api/v1/auth/register/hr", new { })).StatusCode);
        var hrPrefix = $"/api/v1/hr/teacher-applications/{teacherId}/interviews";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(hrPrefix)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(hrPrefix)).StatusCode);
        var adminToken = await AuthFlowTests.Login(client, "interview-admin@example.test", "Staff!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(hrPrefix,
            new ScheduleInterviewRequest(DateTimeOffset.UtcNow.AddDays(2),
                "https://meet.google.com/abc-defg-hij"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(
            $"/api/v1/admin/teacher-applications/{teacherId}/precheck",
            new PrecheckDecisionRequest("Prechecked", "Reviewed private NIC images despite warning."))).StatusCode);
        var interviewerToken = await AuthFlowTests.Login(client, interviewerEmail, "Staff!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", interviewerToken.AccessToken);
        var queue = (await client.GetFromJsonAsync<InterviewQueueItem[]>("/api/v1/hr/teacher-applications"))!;
        Assert.Contains(queue, x => x.TeacherProfileId == teacherId && x.NicCheckStatus == "InvalidFormat");
        var time = DateTimeOffset.UtcNow.AddDays(2);
        const string firstLink = "https://meet.google.com/abc-defg-hij";
        const string secondLink = "https://meet.google.com/klm-nopq-rst";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(hrPrefix,
            new ScheduleInterviewRequest(time, "https://example.com/abc-defg-hij"))).StatusCode);
        var scheduled = await client.PostAsJsonAsync(hrPrefix, new ScheduleInterviewRequest(time, firstLink));
        Assert.Equal(HttpStatusCode.Created, scheduled.StatusCode);
        Assert.True(scheduled.Headers.CacheControl?.NoStore);
        var first = (await scheduled.Content.ReadFromJsonAsync<StaffInterview>())!;
        Assert.Equal("Sent", first.NotificationStatus);
        Assert.Equal((teacherEmail, time, firstLink), host.Email.InterviewNotification);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);
        var teacherHistory = (await client.GetFromJsonAsync<TeacherInterviewView[]>(
            "/api/v1/teachers/me/application/interviews"))!;
        Assert.Single(teacherHistory);
        Assert.Equal(firstLink, teacherHistory[0].MeetLink);
        Assert.Equal("Asia/Colombo", teacherHistory[0].TimeZoneId);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", interviewerToken.AccessToken);
        var rescheduled = await client.PostAsJsonAsync(hrPrefix,
            new ScheduleInterviewRequest(time.AddDays(1), secondLink));
        Assert.Equal(HttpStatusCode.Created, rescheduled.StatusCode);
        var second = (await rescheduled.Content.ReadFromJsonAsync<StaffInterview>())!;
        var staffHistory = (await client.GetFromJsonAsync<StaffInterview[]>(hrPrefix))!;
        Assert.Equal(2, staffHistory.Length);
        Assert.Equal("Rescheduled", staffHistory[0].Result);
        Assert.Equal(firstLink, staffHistory[0].MeetLink);
        Assert.Equal("Scheduled", staffHistory[1].Result);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(
            $"{hrPrefix}/{first.Id}/outcome", new InterviewOutcomeRequest("Passed", "Old appointment"))).StatusCode);
        var more = await client.PostAsJsonAsync($"{hrPrefix}/{second.Id}/outcome",
            new InterviewOutcomeRequest("MoreInformation", "Please show the physical NIC on the call."));
        Assert.Equal(HttpStatusCode.OK, more.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);
        Assert.Equal("Please show the physical NIC on the call.",
            (await client.GetFromJsonAsync<TeacherApplicationResponse>(
                "/api/v1/teachers/me/application/status"))!.InformationRequest);
        teacherHistory = (await client.GetFromJsonAsync<TeacherInterviewView[]>(
            "/api/v1/teachers/me/application/interviews"))!;
        Assert.All(teacherHistory, x => Assert.Null(x.MeetLink));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", interviewerToken.AccessToken);
        host.Email.FailInterviewDelivery = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync(hrPrefix,
            new ScheduleInterviewRequest(time.AddDays(2), firstLink))).StatusCode);
        var third = (await client.GetFromJsonAsync<StaffInterview[]>(hrPrefix))!.Last();
        Assert.Equal("Failed", third.NotificationStatus);
        var retryPath = $"{hrPrefix}/{third.Id}/retry-notification";
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsync(retryPath, null)).StatusCode);
        host.Email.FailInterviewDelivery = false;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(retryPath, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(retryPath, null)).StatusCode);
        Assert.Equal(firstLink, host.Email.InterviewNotification!.Value.MeetLink);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"{hrPrefix}/{third.Id}/outcome",
            new InterviewOutcomeRequest("Passed", "Applicant matched physical NIC on call."))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{hrPrefix}/{third.Id}/outcome",
            new InterviewOutcomeRequest("Failed", "Repeat decision"))).StatusCode);
        using var check = host.Services.CreateScope();
        var profile = await check.ServiceProvider.GetRequiredService<URGuruDbContext>()
            .TeacherProfiles.SingleAsync(t => t.Id == teacherId);
        Assert.Equal("InterviewPassed", profile.ApplicationStage);
        Assert.Equal(VerificationStatus.Pending, profile.VerificationStatus);
        Assert.Equal(3, await check.ServiceProvider.GetRequiredService<URGuruDbContext>()
            .TeacherInterviews.CountAsync(x => x.TeacherProfileId == teacherId));
        const string secondEmail = "second-interview@example.test";
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
            new RegisterTeacherRequest(secondEmail, "Valid!Pass123", "Second Teacher", "bad-nic-2", null,
                new DateOnly(1990, 1, 1), "0712345678", "Colombo"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(secondEmail, host.Email.VerificationToken!))).StatusCode);
        var secondToken = await AuthFlowTests.Login(client, secondEmail, "Valid!Pass123");
        var finalDb = check.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var secondProfile = await finalDb.TeacherProfiles.SingleAsync(t =>
            finalDb.Users.Any(u => u.Id == t.UserId && u.Email == secondEmail));
        var secondTeacher = secondProfile.Id;
        secondProfile.ApplicationStage = "Prechecked";
        await finalDb.SaveChangesAsync();
        var secondPrefix = $"/api/v1/hr/teacher-applications/{secondTeacher}/interviews";
        var failedInterview = (await (await client.PostAsJsonAsync(secondPrefix,
            new ScheduleInterviewRequest(time.AddDays(4), secondLink)))
            .Content.ReadFromJsonAsync<StaffInterview>())!;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(
            $"{secondPrefix}/{failedInterview.Id}/outcome",
            new InterviewOutcomeRequest("Failed", "Applicant did not match physical NIC."))).StatusCode);
        Assert.Equal("InterviewFailed", (await finalDb.TeacherProfiles.AsNoTracking()
            .SingleAsync(t => t.Id == secondTeacher)).ApplicationStage);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secondToken.AccessToken);
        var otherTeacherHistory = (await client.GetFromJsonAsync<TeacherInterviewView[]>(
            "/api/v1/teachers/me/application/interviews"))!;
        Assert.Single(otherTeacherHistory);
        Assert.DoesNotContain(otherTeacherHistory, x => x.Id == first.Id || x.Id == second.Id || x.Id == third.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(hrPrefix)).StatusCode);
    }
}
