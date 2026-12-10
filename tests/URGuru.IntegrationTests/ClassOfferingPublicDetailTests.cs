using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Classes;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class ClassOfferingPublicDetailTests
{
    private static readonly Guid BiologyId = Guid.Parse("77777777-7777-7777-7777-777777777771");
    private static readonly Guid ChemistryId = Guid.Parse("77777777-7777-7777-7777-777777777772");

    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task SeedCatalogAsync(AuthFlowTests.AuthHost host)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        if (!await db.Subjects.AnyAsync(s => s.Id == BiologyId))
        {
            db.Subjects.Add(new Subject
            {
                Id = BiologyId,
                Code = "BIO",
                Name = "Biology",
                IsActive = true
            });
        }

        if (!await db.Subjects.AnyAsync(s => s.Id == ChemistryId))
        {
            db.Subjects.Add(new Subject
            {
                Id = ChemistryId,
                Code = "CHEM",
                Name = "Chemistry",
                IsActive = true
            });
        }

        await db.SaveChangesAsync();
    }

    private static async Task<(Guid TeacherProfileId, Guid UserId)> CreateTeacherAsync(
        AuthFlowTests.AuthHost host,
        string email,
        string name = "Dr. Silva",
        string headline = "Senior Lecturer in Bio Sciences",
        string bio = "25 years of A/L teaching experience",
        VerificationStatus verificationStatus = VerificationStatus.Approved,
        bool isActive = true,
        DateTimeOffset? suspendedAt = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = name,
            IsActive = isActive,
            SuspendedAtUtc = suspendedAt
        };
        db.Users.Add(user);

        var profile = new TeacherProfile
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Headline = headline,
            Bio = bio,
            NicNumber = "197512345678",
            VerificationStatus = verificationStatus,
            VerifiedAtUtc = verificationStatus == VerificationStatus.Approved ? DateTimeOffset.UtcNow : null
        };
        db.TeacherProfiles.Add(profile);

        await db.SaveChangesAsync();
        return (profile.Id, user.Id);
    }

    private static async Task<ClassOffering> CreateClassAsync(
        AuthFlowTests.AuthHost host,
        Guid teacherProfileId,
        string title,
        string description,
        int grade,
        string medium,
        ClassStatus status,
        Guid[] subjectIds,
        DateTimeOffset createdAt)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var offering = new ClassOffering
        {
            Id = Guid.NewGuid(),
            TeacherProfileId = teacherProfileId,
            Title = title,
            Description = description,
            Grade = grade,
            Medium = medium,
            Status = status,
            CreatedAtUtc = createdAt
        };

        foreach (var sid in subjectIds)
        {
            offering.ClassSubjects.Add(new ClassSubject
            {
                ClassOfferingId = offering.Id,
                SubjectId = sid
            });
        }

        db.ClassOfferings.Add(offering);
        await db.SaveChangesAsync();
        return offering;
    }

    private static async Task<DemoVideo> CreateDemoVideoAsync(
        AuthFlowTests.AuthHost host,
        Guid classOfferingId,
        Guid teacherProfileId,
        string title,
        string description,
        int durationSeconds,
        DemoVideoModerationStatus moderationStatus = DemoVideoModerationStatus.Approved,
        DemoVideoProcessingStatus processingStatus = DemoVideoProcessingStatus.Ready,
        DateTimeOffset? publishedAt = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var demo = new DemoVideo { RightsDeclared = true,
            Id = Guid.NewGuid(),
            ClassOfferingId = classOfferingId,
            TeacherProfileId = teacherProfileId,
            Title = title,
            Description = description,
            DurationSeconds = durationSeconds,
            SecureStorageKey = "s3://private-bucket/sensitive-key-" + Guid.NewGuid(),
            ProviderAssetId = "asset-secret-" + Guid.NewGuid(),
            ModerationStatus = moderationStatus,
            ProcessingStatus = processingStatus,
            PublishedAtUtc = publishedAt ?? (moderationStatus == DemoVideoModerationStatus.Approved ? DateTimeOffset.UtcNow : null),
            ReviewedByAdminId = Guid.NewGuid(),
            RejectionReason = moderationStatus == DemoVideoModerationStatus.Rejected ? "Quality check failed" : null
        };

        db.DemoVideos.Add(demo);
        await db.SaveChangesAsync();
        return demo;
    }

    [Fact]
    public async Task Anonymous_request_returns_published_class_details_with_cache_headers()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (teacherProfileId, _) = await CreateTeacherAsync(host, "detail-anon@example.test", "Prof. Perera", "Chief Botanist", "Expert bio instructor");
        var offering = await CreateClassAsync(host, teacherProfileId, "Combined A/L Biology", "Comprehensive cell biology and genetics unit.", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // Anonymous client (no auth header)
        client.DefaultRequestHeaders.Authorization = null;

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Verify cache headers
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-cache", response.Headers.Pragma.Select(p => p.Name));

        var detail = await response.Content.ReadFromJsonAsync<PublicClassOfferingDetailResponse>();
        Assert.NotNull(detail);
        Assert.Equal(offering.Id, detail.Id);
        Assert.Equal("Combined A/L Biology", detail.Title);
        Assert.Equal("Comprehensive cell biology and genetics unit.", detail.Description);
        Assert.Equal(12, detail.Grade);
        Assert.Equal("Tamil", detail.Medium);
        Assert.False(detail.HasDemoVideo);
        Assert.Empty(detail.DemoVideos);

        // Teacher fields
        Assert.Equal(teacherProfileId, detail.Teacher.Id);
        Assert.Equal("Prof. Perera", detail.Teacher.Name);
        Assert.Equal("Chief Botanist", detail.Teacher.Headline);
        Assert.Equal("Expert bio instructor", detail.Teacher.Bio);

        // Subject fields
        Assert.Single(detail.Subjects);
        Assert.Equal(BiologyId, detail.Subjects[0].Id);
        Assert.Equal("Biology", detail.Subjects[0].Name);
    }

    [Fact]
    public async Task Nonexistent_class_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var response = await client.GetAsync($"/api/v1/classes/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Draft_and_archived_classes_return_404_without_leaking_existence()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (tId, _) = await CreateTeacherAsync(host, "draft-archived@example.test");
        var draft = await CreateClassAsync(host, tId, "Draft Class", "Not published yet", 12, "Tamil", ClassStatus.Draft, [BiologyId], DateTimeOffset.UtcNow);
        var archived = await CreateClassAsync(host, tId, "Archived Class", "Past term", 13, "English", ClassStatus.Archived, [BiologyId], DateTimeOffset.UtcNow);

        var draftRes = await client.GetAsync($"/api/v1/classes/{draft.Id}");
        Assert.Equal(HttpStatusCode.NotFound, draftRes.StatusCode);

        var archivedRes = await client.GetAsync($"/api/v1/classes/{archived.Id}");
        Assert.Equal(HttpStatusCode.NotFound, archivedRes.StatusCode);
    }

    [Fact]
    public async Task Unapproved_inactive_or_suspended_teacher_classes_return_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        // 1. Pending verification teacher
        var (tPending, _) = await CreateTeacherAsync(host, "pending-t@example.test", verificationStatus: VerificationStatus.Pending);
        var classPending = await CreateClassAsync(host, tPending, "Pending Teacher Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // 2. Rejected verification teacher
        var (tRejected, _) = await CreateTeacherAsync(host, "rejected-t@example.test", verificationStatus: VerificationStatus.Rejected);
        var classRejected = await CreateClassAsync(host, tRejected, "Rejected Teacher Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // 3. Inactive teacher user
        var (tInactive, _) = await CreateTeacherAsync(host, "inactive-t@example.test", isActive: false);
        var classInactive = await CreateClassAsync(host, tInactive, "Inactive Teacher Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // 4. Suspended teacher user
        var (tSuspended, _) = await CreateTeacherAsync(host, "suspended-t@example.test", suspendedAt: DateTimeOffset.UtcNow);
        var classSuspended = await CreateClassAsync(host, tSuspended, "Suspended Teacher Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        var res1 = await client.GetAsync($"/api/v1/classes/{classPending.Id}");
        var res2 = await client.GetAsync($"/api/v1/classes/{classRejected.Id}");
        var res3 = await client.GetAsync($"/api/v1/classes/{classInactive.Id}");
        var res4 = await client.GetAsync($"/api/v1/classes/{classSuspended.Id}");

        Assert.Equal(HttpStatusCode.NotFound, res1.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, res2.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, res3.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, res4.StatusCode);
    }

    [Fact]
    public async Task Visibility_matches_public_browse_endpoint()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (tApproved, _) = await CreateTeacherAsync(host, "visible-t@example.test");
        var (tSuspended, _) = await CreateTeacherAsync(host, "hidden-t@example.test", suspendedAt: DateTimeOffset.UtcNow);

        var visibleClass = await CreateClassAsync(host, tApproved, "Visible Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);
        var hiddenDraft = await CreateClassAsync(host, tApproved, "Hidden Draft", "Desc", 12, "Tamil", ClassStatus.Draft, [BiologyId], DateTimeOffset.UtcNow);
        var hiddenSuspended = await CreateClassAsync(host, tSuspended, "Hidden Suspended", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // Query list endpoint
        var listRes = await client.GetAsync("/api/v1/classes");
        var listData = await listRes.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.NotNull(listData);

        var listedIds = listData.Items.Select(x => x.Id).ToHashSet();
        Assert.Contains(visibleClass.Id, listedIds);
        Assert.DoesNotContain(hiddenDraft.Id, listedIds);
        Assert.DoesNotContain(hiddenSuspended.Id, listedIds);

        // Query detail endpoint for each
        var detailVisible = await client.GetAsync($"/api/v1/classes/{visibleClass.Id}");
        Assert.Equal(HttpStatusCode.OK, detailVisible.StatusCode);

        var detailDraft = await client.GetAsync($"/api/v1/classes/{hiddenDraft.Id}");
        Assert.Equal(HttpStatusCode.NotFound, detailDraft.StatusCode);

        var detailSuspended = await client.GetAsync($"/api/v1/classes/{hiddenSuspended.Id}");
        Assert.Equal(HttpStatusCode.NotFound, detailSuspended.StatusCode);
    }

    [Fact]
    public async Task Subject_and_safe_teacher_fields_are_correct()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (tId, _) = await CreateTeacherAsync(host, "multi-subject@example.test", "Dr. A. Perera", "Head of Science", "Renowned lecturer");
        var offering = await CreateClassAsync(host, tId, "Bio + Chem Dual", "Dual coverage", 13, "English", ClassStatus.Published, [BiologyId, ChemistryId], DateTimeOffset.UtcNow);

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var detail = await response.Content.ReadFromJsonAsync<PublicClassOfferingDetailResponse>();
        Assert.NotNull(detail);
        Assert.Equal(2, detail.Subjects.Count);

        var names = detail.Subjects.Select(s => s.Name).OrderBy(n => n).ToList();
        Assert.Equal(["Biology", "Chemistry"], names);

        Assert.Equal("Dr. A. Perera", detail.Teacher.Name);
        Assert.Equal("Head of Science", detail.Teacher.Headline);
        Assert.Equal("Renowned lecturer", detail.Teacher.Bio);
    }

    [Fact]
    public async Task Demo_eligibility_and_private_media_protections()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (tId, _) = await CreateTeacherAsync(host, "demo-teacher@example.test");
        var offering = await CreateClassAsync(host, tId, "Class with Demos", "Desc", 12, "Sinhala", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // 1. Approved + Ready + Published -> Should be included
        var validDemo = await CreateDemoVideoAsync(host, offering.Id, tId, "Approved Demo", "Introductory lesson preview", 180,
            moderationStatus: DemoVideoModerationStatus.Approved,
            processingStatus: DemoVideoProcessingStatus.Ready,
            publishedAt: DateTimeOffset.UtcNow);

        // 2. Pending moderation -> MUST NOT appear
        await CreateDemoVideoAsync(host, offering.Id, tId, "Pending Demo", "Pending review", 200,
            moderationStatus: DemoVideoModerationStatus.Pending,
            processingStatus: DemoVideoProcessingStatus.Ready);

        // 3. Processing / Uploading -> MUST NOT appear
        await CreateDemoVideoAsync(host, offering.Id, tId, "Uploading Demo", "Still uploading", 250,
            moderationStatus: DemoVideoModerationStatus.Approved,
            processingStatus: DemoVideoProcessingStatus.Uploading);

        // 4. Unpublished (PublishedAtUtc == null) -> MUST NOT appear
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var unpub = new DemoVideo { RightsDeclared = true,
                Id = Guid.NewGuid(),
                ClassOfferingId = offering.Id,
                TeacherProfileId = tId,
                Title = "Unpublished Demo",
                Description = "Not published yet",
                DurationSeconds = 300,
                SecureStorageKey = "s3://private-bucket/secret-key-unpub",
                ModerationStatus = DemoVideoModerationStatus.Approved,
                ProcessingStatus = DemoVideoProcessingStatus.Ready,
                PublishedAtUtc = null
            };
            db.DemoVideos.Add(unpub);
            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var detail = await response.Content.ReadFromJsonAsync<PublicClassOfferingDetailResponse>();
        Assert.NotNull(detail);
        Assert.True(detail.HasDemoVideo);
        Assert.Single(detail.DemoVideos);
        Assert.Equal(validDemo.Id, detail.DemoVideos[0].Id);
        Assert.Equal("Approved Demo", detail.DemoVideos[0].Title);
        Assert.Equal("Introductory lesson preview", detail.DemoVideos[0].Description);
        Assert.Equal(180, detail.DemoVideos[0].DurationSeconds);

        // Security check: Raw payload must NEVER leak storage keys, admin IDs, or provider asset IDs
        var rawJson = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("s3://", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("storageKey", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("providerAssetId", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("reviewedByAdminId", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("rejectionReason", rawJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Public_response_excludes_private_fields_and_unsupported_pricing()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (tId, userId) = await CreateTeacherAsync(host, "security-audit@example.test");
        var offering = await CreateClassAsync(host, tId, "Security Audited Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();

        // Ensure sensitive teacher profile data is never leaked
        Assert.DoesNotContain(userId.ToString(), rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("197512345678", rawJson); // NIC
        Assert.DoesNotContain("security-audit@example.test", rawJson); // Email
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", rawJson, StringComparison.OrdinalIgnoreCase);

        // Ensure no internal relations or uncalculated pricing placeholders
        Assert.DoesNotContain("enrollments", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("seatReservations", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("classBatches", rawJson, StringComparison.OrdinalIgnoreCase);

        // Parse with JsonDocument to ensure no zero placeholder price is present
        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;
        Assert.False(root.TryGetProperty("price", out _), "Price should not be present on class level where batch pricing applies.");
        Assert.False(root.TryGetProperty("hourlyRate", out _), "Hourly rate should not be exposed.");
    }
}
