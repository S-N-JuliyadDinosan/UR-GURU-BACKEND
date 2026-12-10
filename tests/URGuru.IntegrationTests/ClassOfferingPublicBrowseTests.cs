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

public sealed class ClassOfferingPublicBrowseTests
{
    private static readonly Guid BiologyId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid ChemistryId = Guid.Parse("66666666-6666-6666-6666-666666666662");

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
        string name = "Prof. Perera",
        string headline = "Top Bio Guru",
        string bio = "30 years teaching A/L Biology",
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
            NicNumber = "198012345678",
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

    [Fact]
    public async Task Anonymous_browsing_succeeds_with_cache_headers()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (tId, _) = await CreateTeacherAsync(host, "teacher-anon@example.test");
        await CreateClassAsync(host, tId, "Public Bio Class", "Bio Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // No Authorization header
        client.DefaultRequestHeaders.Authorization = null;

        var response = await client.GetAsync("/api/v1/classes");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Verify cache headers
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-cache", response.Headers.Pragma.Select(p => p.Name));

        var result = await response.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.NotNull(result);
        Assert.Equal(1, result.TotalCount);
        Assert.Single(result.Items);
        Assert.Equal("Public Bio Class", result.Items[0].Title);
    }

    [Fact]
    public async Task Published_classes_from_eligible_teachers_are_visible()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (tId, _) = await CreateTeacherAsync(host, "eligible-teacher@example.test", name: "Dr. Silva", headline: "Lead Chemist", bio: "Ph.D. in Organic Chemistry");
        var classOffering = await CreateClassAsync(host, tId, "Chemistry Masterclass 2026", "Comprehensive theory", 12, "English", ClassStatus.Published, [ChemistryId], DateTimeOffset.UtcNow);

        // Seed an approved published demo video
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            db.DemoVideos.Add(new DemoVideo { RightsDeclared = true,
                Id = Guid.NewGuid(),
                TeacherProfileId = tId,
                ClassOfferingId = classOffering.Id,
                Title = "Organic Chem Demo",
                ModerationStatus = DemoVideoModerationStatus.Approved,
                ProcessingStatus = DemoVideoProcessingStatus.Ready,
                PublishedAtUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync("/api/v1/classes");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.NotNull(result);
        Assert.Single(result.Items);

        var item = result.Items[0];
        Assert.Equal(classOffering.Id, item.Id);
        Assert.Equal("Chemistry Masterclass 2026", item.Title);
        Assert.Equal("Comprehensive theory", item.Description);
        Assert.Equal(12, item.Grade);
        Assert.Equal("English", item.Medium);
        Assert.True(item.HasDemoVideo);

        // Safe teacher info
        Assert.Equal(tId, item.Teacher.Id);
        Assert.Equal("Dr. Silva", item.Teacher.Name);
        Assert.Equal("Lead Chemist", item.Teacher.Headline);
        Assert.Equal("Ph.D. in Organic Chemistry", item.Teacher.Bio);

        // Subject info
        Assert.Single(item.Subjects);
        Assert.Equal(ChemistryId, item.Subjects[0].Id);
        Assert.Equal("Chemistry", item.Subjects[0].Name);
    }

    [Fact]
    public async Task Draft_and_archived_classes_are_excluded()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (tId, _) = await CreateTeacherAsync(host, "draft-archive@example.test");
        await CreateClassAsync(host, tId, "Draft Class", "Desc", 12, "Tamil", ClassStatus.Draft, [BiologyId], DateTimeOffset.UtcNow);
        await CreateClassAsync(host, tId, "Archived Class", "Desc", 12, "Tamil", ClassStatus.Archived, [BiologyId], DateTimeOffset.UtcNow);
        await CreateClassAsync(host, tId, "Published Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        var response = await client.GetAsync("/api/v1/classes");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.NotNull(result);
        Assert.Equal(1, result.TotalCount);
        Assert.Single(result.Items);
        Assert.Equal("Published Class", result.Items[0].Title);
    }

    [Fact]
    public async Task Unapproved_inactive_and_suspended_teachers_classes_are_excluded()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        // 1. Pending teacher
        var (pendingTeacher, _) = await CreateTeacherAsync(host, "pending@example.test", verificationStatus: VerificationStatus.Pending);
        await CreateClassAsync(host, pendingTeacher, "Pending Teacher Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // 2. Rejected teacher
        var (rejectedTeacher, _) = await CreateTeacherAsync(host, "rejected@example.test", verificationStatus: VerificationStatus.Rejected);
        await CreateClassAsync(host, rejectedTeacher, "Rejected Teacher Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // 3. Inactive teacher
        var (inactiveTeacher, _) = await CreateTeacherAsync(host, "inactive@example.test", isActive: false);
        await CreateClassAsync(host, inactiveTeacher, "Inactive Teacher Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // 4. Suspended teacher
        var (suspendedTeacher, _) = await CreateTeacherAsync(host, "suspended@example.test", suspendedAt: DateTimeOffset.UtcNow);
        await CreateClassAsync(host, suspendedTeacher, "Suspended Teacher Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        // 5. Eligible teacher
        var (goodTeacher, _) = await CreateTeacherAsync(host, "good@example.test");
        await CreateClassAsync(host, goodTeacher, "Good Teacher Class", "Desc", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        var response = await client.GetAsync("/api/v1/classes");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.NotNull(result);
        Assert.Equal(1, result.TotalCount);
        Assert.Single(result.Items);
        Assert.Equal("Good Teacher Class", result.Items[0].Title);
    }

    [Fact]
    public async Task Filter_by_grade_medium_subject_and_search()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (t1, _) = await CreateTeacherAsync(host, "teacher-filter1@example.test", name: "Kamal Hassan");
        var (t2, _) = await CreateTeacherAsync(host, "teacher-filter2@example.test", name: "Sunil Silva");

        // Class 1: Grade 12, Tamil, Biology, Title: "A/L Bio Cell Biology"
        await CreateClassAsync(host, t1, "A/L Bio Cell Biology", "Cell division theory", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow.AddMinutes(-10));

        // Class 2: Grade 13, Sinhala, Chemistry, Title: "Advanced Inorganic Chemistry"
        await CreateClassAsync(host, t2, "Advanced Inorganic Chemistry", "Periodic table deep dive", 13, "Sinhala", ClassStatus.Published, [ChemistryId], DateTimeOffset.UtcNow.AddMinutes(-5));

        // Class 3: Grade 12, English, Both Bio & Chem, Title: "Fast Track Medical Revision"
        await CreateClassAsync(host, t1, "Fast Track Medical Revision", "Both bio and chem review", 12, "English", ClassStatus.Published, [BiologyId, ChemistryId], DateTimeOffset.UtcNow);

        // 1. Filter by grade = 13
        var respGrade13 = await client.GetAsync("/api/v1/classes?grade=13");
        var res13 = await respGrade13.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.Equal(1, res13!.TotalCount);
        Assert.Equal("Advanced Inorganic Chemistry", res13.Items[0].Title);

        // 2. Filter by medium = Tamil
        var respTamil = await client.GetAsync("/api/v1/classes?medium=Tamil");
        var resTamil = await respTamil.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.Equal(1, resTamil!.TotalCount);
        Assert.Equal("A/L Bio Cell Biology", resTamil.Items[0].Title);

        // 3. Filter by subject = Chemistry
        var respChem = await client.GetAsync($"/api/v1/classes?subjectId={ChemistryId}");
        var resChem = await respChem.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.Equal(2, resChem!.TotalCount);

        // 4. Search by teacher name "Sunil"
        var respSearch = await client.GetAsync("/api/v1/classes?search=Sunil");
        var resSearch = await respSearch.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.Equal(1, resSearch!.TotalCount);
        Assert.Equal("Advanced Inorganic Chemistry", resSearch.Items[0].Title);

        // 5. Combined filter: Grade 12 + English + Chemistry
        var respCombined = await client.GetAsync($"/api/v1/classes?grade=12&medium=English&subjectId={ChemistryId}");
        var resCombined = await respCombined.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.Equal(1, resCombined!.TotalCount);
        Assert.Equal("Fast Track Medical Revision", resCombined.Items[0].Title);
    }

    [Fact]
    public async Task Invalid_filter_input_returns_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        // 1. Invalid grade (must be 12 or 13)
        var respGrade = await client.GetAsync("/api/v1/classes?grade=10");
        Assert.Equal(HttpStatusCode.BadRequest, respGrade.StatusCode);

        // 2. Invalid medium
        var respMed = await client.GetAsync("/api/v1/classes?medium=Spanish");
        Assert.Equal(HttpStatusCode.BadRequest, respMed.StatusCode);

        // 3. Search term > 100 characters
        var longSearch = new string('A', 101);
        var respSearch = await client.GetAsync($"/api/v1/classes?search={longSearch}");
        Assert.Equal(HttpStatusCode.BadRequest, respSearch.StatusCode);

        // 4. Invalid page (< 1)
        var respPage = await client.GetAsync("/api/v1/classes?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, respPage.StatusCode);

        // 5. Invalid pageSize (> 100)
        var respPageSize = await client.GetAsync("/api/v1/classes?pageSize=101");
        Assert.Equal(HttpStatusCode.BadRequest, respPageSize.StatusCode);
    }

    [Fact]
    public async Task Empty_collection_returns_200_with_empty_items()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var response = await client.GetAsync("/api/v1/classes");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.NotNull(result);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(0, result.TotalPages);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task Public_response_excludes_private_fields()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (tId, uId) = await CreateTeacherAsync(host, "secret-leak-test@example.test", headline: "Bio Specialist", bio: "Bio Bio");
        await CreateClassAsync(host, tId, "Privacy Class", "No leaks", 12, "Tamil", ClassStatus.Published, [BiologyId], DateTimeOffset.UtcNow);

        var response = await client.GetAsync("/api/v1/classes");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();

        // Must NOT contain sensitive teacher / user fields
        Assert.DoesNotContain("secret-leak-test@example.test", rawJson);
        Assert.DoesNotContain("198012345678", rawJson); // NIC
        Assert.DoesNotContain("nicNumber", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(uId.ToString(), rawJson); // User ID
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("phoneNumber", rawJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Pagination_and_stable_ordering()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (tId, _) = await CreateTeacherAsync(host, "pagination-test@example.test");

        var now = DateTimeOffset.UtcNow;
        for (int i = 1; i <= 5; i++)
        {
            await CreateClassAsync(host, tId, $"Class {i:D2}", $"Desc {i}", 12, "Tamil", ClassStatus.Published, [BiologyId], now.AddMinutes(i));
        }

        // Page 1, PageSize 2 -> Should return Class 05, Class 04 (newest first)
        var resp1 = await client.GetAsync("/api/v1/classes?page=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
        var res1 = await resp1.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.Equal(5, res1!.TotalCount);
        Assert.Equal(3, res1.TotalPages);
        Assert.Equal(2, res1.Items.Count);
        Assert.Equal("Class 05", res1.Items[0].Title);
        Assert.Equal("Class 04", res1.Items[1].Title);

        // Page 2, PageSize 2 -> Should return Class 03, Class 02
        var resp2 = await client.GetAsync("/api/v1/classes?page=2&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
        var res2 = await resp2.Content.ReadFromJsonAsync<PagedResult<PublicClassOfferingResponse>>();
        Assert.Equal(2, res2!.Items.Count);
        Assert.Equal("Class 03", res2.Items[0].Title);
        Assert.Equal("Class 02", res2.Items[1].Title);
    }
}
