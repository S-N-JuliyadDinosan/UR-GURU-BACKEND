using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Discovery;
using URGuru.Api.Persistence;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class DiscoveryTests
{
    private static readonly Guid Bio = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Chemistry = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Physics = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static HttpClient Client(AuthFlowTests.AuthHost host) => host.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task<(Guid approved, Guid classId, Guid secondClass)> Seed(AuthFlowTests.AuthHost host)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var stream = Guid.NewGuid();
        db.Streams.Add(new URGuru.Modules.Catalog.Domain.Stream { Id = stream, Code = "BIO", Name = "Biological Science" });
        db.Subjects.AddRange(new Subject { Id = Chemistry, Code = "CHEM", Name = "Chemistry" },
            new Subject { Id = Physics, Code = "PHYS", Name = "Physics" });
        db.StreamSubjects.AddRange(new StreamSubject { StreamId = stream, SubjectId = Chemistry },
            new StreamSubject { StreamId = stream, SubjectId = Physics });
        var teacherIds = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
        var names = new[] { "Alice Tutor", "Bob Tutor", "Pending Tutor", "Rejected Tutor", "Suspended Tutor", "Inactive Tutor" };
        for (var i = 0; i < teacherIds.Length; i++)
        {
            var userId = Guid.NewGuid();
            db.Users.Add(new ApplicationUser { Id = userId, UserName = names[i], NormalizedUserName = names[i].ToUpperInvariant(),
                Email = $"private{i}@example.test", FullName = names[i], PhoneNumber = "0712345678",
                IsActive = i != 5, SuspendedAtUtc = i == 4 ? DateTimeOffset.UtcNow : null });
            db.TeacherProfiles.Add(new TeacherProfile { Id = teacherIds[i], UserId = userId,
                Headline = "A/L science", Bio = "Public biography", NicNumber = "private-nic",
                VerificationStatus = i == 2 ? VerificationStatus.Pending : i == 3 ? VerificationStatus.Rejected : VerificationStatus.Approved });
        }
        var classIds = Enumerable.Range(0, 7).Select(_ => Guid.NewGuid()).ToArray();
        for (var i = 0; i < teacherIds.Length; i++)
        {
            db.ClassOfferings.Add(new ClassOffering { Id = classIds[i], TeacherProfileId = teacherIds[i],
                Title = "Chemistry class", Grade = 12, Medium = "Tamil", Status = ClassStatus.Published });
            db.ClassSubjects.Add(new ClassSubject { ClassOfferingId = classIds[i], SubjectId = Chemistry });
        }
        db.ClassOfferings.Add(new ClassOffering { Id = classIds[6], TeacherProfileId = teacherIds[0],
            Title = "Physics class", Grade = 13, Medium = "English", Status = ClassStatus.Published });
        db.ClassSubjects.Add(new ClassSubject { ClassOfferingId = classIds[6], SubjectId = Physics });
        var draft = Guid.NewGuid();
        db.ClassOfferings.Add(new ClassOffering { Id = draft, TeacherProfileId = teacherIds[0],
            Title = "Private draft", Grade = 12, Medium = "Tamil", Status = ClassStatus.Draft });
        db.ClassSubjects.Add(new ClassSubject { ClassOfferingId = draft, SubjectId = Chemistry });
        var archived = Guid.NewGuid();
        db.ClassOfferings.Add(new ClassOffering { Id = archived, TeacherProfileId = teacherIds[0],
            Title = "Archived class", Grade = 12, Medium = "Tamil", Status = ClassStatus.Archived });
        db.ClassSubjects.Add(new ClassSubject { ClassOfferingId = archived, SubjectId = Chemistry });
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Asia/Colombo").DateTime);
        var batch = Guid.NewGuid();
        db.ClassBatches.Add(new ClassBatch { Id = batch, ClassOfferingId = classIds[0], Status = BatchStatus.Scheduled,
            StartsOn = today, EndsOn = today.AddDays(60) });
        db.BatchSchedules.Add(new BatchSchedule { Id = Guid.NewGuid(), BatchId = batch,
            DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(10, 0),
            EffectiveFrom = today, TimeZoneId = "Asia/Colombo" });
        db.PricingPolicies.Add(new PricingPolicy { Id = Guid.NewGuid(), CreatedByAdminId = Guid.NewGuid(),
            HourlyRate = 1500m, EffectiveFromUtc = DateTimeOffset.UtcNow.AddDays(-1) });
        db.DemoVideos.AddRange(
            new DemoVideo { RightsDeclared = true, Id = Guid.NewGuid(), TeacherProfileId = teacherIds[0], ClassOfferingId = classIds[0],
                SecureStorageKey = "private-media", ProcessingStatus = DemoVideoProcessingStatus.Ready,
                ModerationStatus = DemoVideoModerationStatus.Approved, PublishedAtUtc = DateTimeOffset.UtcNow },
            new DemoVideo { RightsDeclared = true, Id = Guid.NewGuid(), TeacherProfileId = teacherIds[1], ClassOfferingId = classIds[1],
                SecureStorageKey = "private-failed", ProcessingStatus = DemoVideoProcessingStatus.Failed,
                ModerationStatus = DemoVideoModerationStatus.Approved, PublishedAtUtc = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        return (teacherIds[0], classIds[0], classIds[6]);
    }

    [Fact]
    public async Task Anonymous_visibility_filters_pagination_privacy_and_live_status_changes()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        var (teacher, classId, otherClass) = await Seed(host);
        var browse = await client.GetFromJsonAsync<Page<TeacherSummary>>("/api/v1/teachers");
        Assert.Equal(2, browse!.TotalCount);
        Assert.Equal(new[] { "Alice Tutor", "Bob Tutor" }, browse.Items.Select(t => t.DisplayName));
        Assert.Equal(2, browse.Items[0].Classes.Count);
        Assert.Equal(1500m, browse.Items[0].Classes[0].HourlyFeeLkr);
        Assert.True(browse.Items[0].Classes[0].HasDemo);
        Assert.Equal(1, (await client.GetFromJsonAsync<Page<TeacherSummary>>("/api/v1/teachers?hasDemo=true"))!.TotalCount);
        Assert.Equal(1, (await client.GetFromJsonAsync<Page<TeacherSummary>>($"/api/v1/teachers?subjectId={Physics}&medium=English"))!.TotalCount);
        Assert.Equal(0, (await client.GetFromJsonAsync<Page<TeacherSummary>>($"/api/v1/teachers?subjectId={Physics}&medium=Tamil"))!.TotalCount);
        Assert.Equal(1, (await client.GetFromJsonAsync<Page<TeacherSummary>>("/api/v1/teachers?minFee=1500&maxFee=1500&day=Monday&slot=09:00&hasDemo=true"))!.TotalCount);
        Assert.Equal(0, (await client.GetFromJsonAsync<Page<TeacherSummary>>("/api/v1/teachers?maxFee=1499"))!.TotalCount);
        Assert.Equal("Bob Tutor", Assert.Single((await client.GetFromJsonAsync<Page<TeacherSummary>>("/api/v1/teachers?page=2&pageSize=1"))!.Items).DisplayName);
        var detail = await client.GetAsync($"/api/v1/teachers/{teacher}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.True(detail.Headers.CacheControl?.NoStore);
        var json = await detail.Content.ReadAsStringAsync();
        foreach (var secret in new[] { "nic", "email", "phone", "storage", "private", "review", "enrollment", "payment" })
            Assert.DoesNotContain(secret, json, StringComparison.OrdinalIgnoreCase);
        var browseJson = await client.GetStringAsync("/api/v1/teachers");
        Assert.Contains("\"day\":\"Monday\"", browseJson);
        foreach (var secret in new[] { "nic", "email", "phone", "storage", "private", "review", "enrollment", "payment" })
            Assert.DoesNotContain(secret, browseJson, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, (await client.GetFromJsonAsync<Page<PublicClass>>($"/api/v1/teachers/{teacher}/classes"))!.TotalCount);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var ineligible = await db.TeacherProfiles.Where(p => db.Users.Any(u => u.Id == p.UserId &&
                u.FullName != "Alice Tutor" && u.FullName != "Bob Tutor")).Select(p => p.Id).ToArrayAsync();
            foreach (var id in ineligible)
            {
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/teachers/{id}")).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/teachers/{id}/classes")).StatusCode);
            }
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/teachers/{Guid.NewGuid()}")).StatusCode);
        var spec = await client.GetStringAsync("/openapi/v1.json");
        Assert.Contains("/api/v1/teachers/{teacherId}/classes", spec);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            (await db.ClassOfferings.SingleAsync(c => c.Id == otherClass)).Status = ClassStatus.Archived;
            await db.SaveChangesAsync();
        }
        Assert.Equal(1, (await client.GetFromJsonAsync<Page<PublicClass>>($"/api/v1/teachers/{teacher}/classes"))!.TotalCount);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            (await db.ClassOfferings.SingleAsync(c => c.Id == classId)).Status = ClassStatus.Draft;
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/teachers/{teacher}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/teachers/{teacher}/classes")).StatusCode);
    }

    [Fact]
    public async Task Missing_or_ambiguous_price_and_unavailable_demo_do_not_hide_teachers()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        await Seed(host);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            db.PricingPolicies.Add(new PricingPolicy { Id = Guid.NewGuid(), CreatedByAdminId = Guid.NewGuid(),
                HourlyRate = 2000, EffectiveFromUtc = DateTimeOffset.UtcNow.AddDays(-1) });
            await db.SaveChangesAsync();
        }
        var all = (await client.GetFromJsonAsync<Page<TeacherSummary>>("/api/v1/teachers"))!;
        Assert.Equal(2, all.TotalCount);
        Assert.All(all.Items.SelectMany(t => t.Classes), c => Assert.Null(c.HourlyFeeLkr));
        Assert.Equal(0, (await client.GetFromJsonAsync<Page<TeacherSummary>>("/api/v1/teachers?minFee=0"))!.TotalCount);
        Assert.False(all.Items.Single(t => t.DisplayName == "Bob Tutor").Classes.Single().HasDemo);
    }

    [Fact]
    public async Task Revoked_approval_and_suspension_remove_teacher_immediately()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        var (teacher, _, _) = await Seed(host);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            (await db.TeacherProfiles.SingleAsync(p => p.Id == teacher)).VerificationStatus = VerificationStatus.Rejected;
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/teachers/{teacher}")).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync(p => p.Id == teacher);
            profile.VerificationStatus = VerificationStatus.Approved;
            (await db.Users.SingleAsync(u => u.Id == profile.UserId)).SuspendedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/teachers/{teacher}")).StatusCode);
        Assert.Equal(1, (await client.GetFromJsonAsync<Page<TeacherSummary>>("/api/v1/teachers"))!.TotalCount);
    }

    [Theory]
    [InlineData("/api/v1/teachers?subjectId=bad")]
    [InlineData("/api/v1/teachers?subjectId=44444444-4444-4444-4444-444444444444")]
    [InlineData("/api/v1/teachers?medium=French")]
    [InlineData("/api/v1/teachers?minFee=200&maxFee=100")]
    [InlineData("/api/v1/teachers?day=Friday&slot=25:00")]
    [InlineData("/api/v1/teachers?slot=09:00")]
    [InlineData("/api/v1/teachers?pageSize=51")]
    [InlineData("/api/v1/teachers?sort=random")]
    [InlineData("/api/v1/teachers/bad")]
    [InlineData("/api/v1/teachers/44444444-4444-4444-4444-444444444444?unexpected=1")]
    [InlineData("/api/v1/teachers/00000000-0000-0000-0000-000000000000/classes")]
    public async Task Invalid_inputs_return_400(string path)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path)).StatusCode);
    }
}
