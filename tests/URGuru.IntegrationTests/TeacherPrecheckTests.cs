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
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class TeacherPrecheckTests
{
    [Fact]
    public async Task Admin_reviews_flagged_nic_requests_information_and_preserves_history_after_resubmission()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        const string teacherEmail = "precheck-teacher@example.test";
        var registration = await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
            new RegisterTeacherRequest(teacherEmail, "Valid!Pass123", "Precheck Teacher", "bad-nic", null,
                new DateOnly(1990, 1, 1), "0712345678", "Colombo"));
        Assert.Equal(HttpStatusCode.Accepted, registration.StatusCode);
        await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(teacherEmail, host.Email.VerificationToken!));
        var teacherToken = await AuthFlowTests.Login(client, teacherEmail, "Valid!Pass123");
        Guid teacherId, documentId = Guid.Empty;
        byte[] image = [1, 2, 3, 4, 5];
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var teacherUserId = await db.Users.Where(u => u.Email == teacherEmail).Select(u => u.Id).SingleAsync();
            var profile = await db.TeacherProfiles.SingleAsync(t => t.UserId == teacherUserId);
            teacherId = profile.Id;
            profile.ApplicationStage = "Submitted";
            profile.ApplicationSubmittedAtUtc = DateTimeOffset.UtcNow;
            profile.CurrentOccupation = "Tutor";
            profile.ExperienceMonths = 12;
            profile.TeachingMedium = "Tamil";
            profile.PossibleNicDuplicate = true;
            var subjectId = Guid.NewGuid();
            var streamId = Guid.NewGuid();
            db.Streams.Add(new URGuru.Modules.Catalog.Domain.Stream { Id = streamId, Code = "BIO", Name = "Biology" });
            db.Subjects.Add(new Subject { Id = subjectId, Code = "BIO", Name = "Biology" });
            db.StreamSubjects.Add(new StreamSubject { StreamId = streamId, SubjectId = subjectId });
            db.TeacherApplicationSubjects.Add(new TeacherApplicationSubject { TeacherProfileId = teacherId, SubjectId = subjectId });
            var storage = scope.ServiceProvider.GetRequiredService<IPrivateStorageProvider>();
            foreach (var slot in new[] { "Application_NIC_Front", "Application_NIC_Back", "Application_Face" })
            {
                var id = Guid.NewGuid();
                if (slot == "Application_NIC_Front") documentId = id;
                var key = $"teachers/{teacherId:N}/application/{id:N}.png";
                await storage.SaveAsync(new MemoryStream(image), key, ".png", "image/png", CancellationToken.None);
                db.TeacherIdentityDocuments.Add(new TeacherIdentityDocument { Id = id,
                    TeacherProfileId = teacherId, DocumentType = slot, SecureStorageKey = key,
                    ContentType = "image/png", FileSizeBytes = image.Length });
            }
            await db.SaveChangesAsync();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = new ApplicationUser { Id = Guid.NewGuid(), UserName = "precheck-admin@example.test",
                Email = "precheck-admin@example.test", FullName = "Precheck Admin", EmailConfirmed = true,
                IsActive = true, SecurityStamp = Guid.NewGuid().ToString() };
            Assert.True((await manager.CreateAsync(admin, "Admin!Pass123")).Succeeded);
            Assert.True((await manager.AddToRoleAsync(admin, UserRoles.Admin)).Succeeded);
        }
        var prefix = $"/api/v1/admin/teacher-applications/{teacherId}";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(prefix)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(prefix)).StatusCode);
        var adminToken = await AuthFlowTests.Login(client, "precheck-admin@example.test", "Admin!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);
        var queue = (await client.GetFromJsonAsync<PrecheckQueueItem[]>("/api/v1/admin/teacher-applications"))!;
        Assert.Contains(queue, x => x.TeacherProfileId == teacherId && x.PossibleNicDuplicate);
        var detailResponse = await client.GetAsync(prefix);
        Assert.True(detailResponse.Headers.CacheControl?.NoStore);
        var detail = (await detailResponse.Content.ReadFromJsonAsync<PrecheckDetail>())!;
        Assert.Equal("InvalidFormat", detail.NicCheckStatus);
        Assert.True(detail.PossibleNicDuplicate);
        Assert.Equal("bad-nic", detail.NicNumber);
        Assert.DoesNotContain("secureStorageKey", await detailResponse.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        var document = await client.GetAsync($"{prefix}/images/{documentId}");
        Assert.Equal(HttpStatusCode.OK, document.StatusCode);
        Assert.Equal(image, await document.Content.ReadAsByteArrayAsync());
        Assert.True(document.Headers.CacheControl?.NoStore);
        using (var scope = host.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var dualRoleTeacher = (await manager.FindByEmailAsync(teacherEmail))!;
            Assert.True((await manager.AddToRoleAsync(dualRoleTeacher, UserRoles.Admin)).Succeeded);
        }
        teacherToken = await AuthFlowTests.Login(client, teacherEmail, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"{prefix}/precheck",
            new PrecheckDecisionRequest("Prechecked", "Self review attempt"))).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{prefix}/precheck",
            new PrecheckDecisionRequest("MoreInformation", ""))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"{prefix}/precheck",
            new PrecheckDecisionRequest("MoreInformation", "Please explain the NIC mismatch."))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{prefix}/precheck",
            new PrecheckDecisionRequest("Prechecked", "Reviewed the evidence."))).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);
        var status = (await client.GetFromJsonAsync<TeacherApplicationResponse>("/api/v1/teachers/me/application/status"))!;
        Assert.Equal("MoreInformation", status.Stage);
        Assert.Equal("Please explain the NIC mismatch.", status.InformationRequest);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/teachers/me/application",
            new SaveTeacherApplicationRequest("Tutor", null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsync("/api/v1/teachers/me/application/submit", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"{prefix}/precheck",
            new PrecheckDecisionRequest("Prechecked", "Compared the flagged NIC and private images."))).StatusCode);
        detail = (await client.GetFromJsonAsync<PrecheckDetail>(prefix))!;
        Assert.Equal("Prechecked", detail.Stage);
        Assert.Equal(2, detail.History.Count);
        Assert.Equal(new[] { "MoreInformation", "Prechecked" }, detail.History.Select(x => x.Decision));
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/admin/teacher-applications/{Guid.NewGuid()}/images/{documentId}")).StatusCode);
    }
}
