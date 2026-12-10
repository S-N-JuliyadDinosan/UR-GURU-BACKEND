using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Classes;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class ClassOfferingCreationTests
{
    private static readonly Guid BiologyId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid ChemistryId = Guid.Parse("66666666-6666-6666-6666-666666666662");
    private static readonly Guid PhysicsId = Guid.Parse("66666666-6666-6666-6666-666666666663"); // No syllabus seeded
    private static readonly Guid BioSyllabusId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid ChemSyllabusId = Guid.Parse("22222222-3333-4444-5555-666666666666");

    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static StringContent CreateJson(object obj) =>
        new(JsonSerializer.Serialize(obj), Encoding.UTF8, "application/json");

    private static StringContent CreateRawJson(string rawJson) =>
        new(rawJson, Encoding.UTF8, "application/json");

    private static async Task SeedSyllabusesAsync(AuthFlowTests.AuthHost host)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        if (!await db.SyllabusVersions.AnyAsync(s => s.Id == BioSyllabusId))
        {
            db.SyllabusVersions.Add(new SyllabusVersion
            {
                Id = BioSyllabusId,
                SubjectId = BiologyId,
                VersionName = "Biology 2019 Curriculum",
                EffectiveYear = 2019,
                IsCurrent = true
            });
        }

        if (!await db.SyllabusVersions.AnyAsync(s => s.Id == ChemSyllabusId))
        {
            db.SyllabusVersions.Add(new SyllabusVersion
            {
                Id = ChemSyllabusId,
                SubjectId = ChemistryId,
                VersionName = "Chemistry 2019 Curriculum",
                EffectiveYear = 2019,
                IsCurrent = true
            });
        }

        await db.SaveChangesAsync();
    }

    private static async Task<string> RegisterTeacherAndLoginAsync(
        HttpClient client,
        AuthFlowTests.AuthHost host,
        string email,
        string password = "Valid!Pass123",
        string nic = "912345678V",
        string headline = "Experienced Bio Teacher")
    {
        var reg = new RegisterTeacherRequest(email, password, "Teacher Tester", nic, headline);
        var regResponse = await client.PostAsJsonAsync("/api/v1/auth/register/teacher", reg);
        Assert.Equal(HttpStatusCode.Accepted, regResponse.StatusCode);

        var verifyResponse = await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        Assert.Equal(HttpStatusCode.NoContent, verifyResponse.StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync(p =>
                db.Users.Any(u => u.Id == p.UserId && u.Email == email));
            profile.VerificationStatus = VerificationStatus.Approved;
            profile.VerifiedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        var token = await AuthFlowTests.Login(client, email, password);
        return token.AccessToken;
    }

    [Fact]
    public async Task Anonymous_request_returns_401()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var payload = new CreateClassOfferingRequest(
            Title: "A/L Biology 2026 Batch",
            Description: "Comprehensive biology theory class for grade 12 students.",
            Grade: 12,
            Medium: "Tamil",
            SubjectIds: [BiologyId]
        );

        var response = await client.PostAsync("/api/v1/teacher/classes", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Student_and_admin_without_teacher_role_return_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        // 1. Student caller
        await AuthFlowTests.RegisterAndVerify(client, host, "student@example.test");
        var studentToken = await AuthFlowTests.Login(client, "student@example.test", "Valid!Pass123");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);
        var payload = new CreateClassOfferingRequest(
            Title: "Student Trying Class Creation",
            Description: "Should be forbidden",
            Grade: 12,
            Medium: "Tamil",
            SubjectIds: [BiologyId]
        );

        var studentResponse = await client.PostAsync("/api/v1/teacher/classes", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Forbidden, studentResponse.StatusCode);

        // 2. Admin caller without Teacher role
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var adminUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "admin@example.test",
                Email = "admin@example.test",
                FullName = "System Admin",
                EmailConfirmed = true,
                IsActive = true,
                SecurityStamp = Guid.NewGuid().ToString()
            };
            Assert.True((await userManager.CreateAsync(adminUser, "Admin!Pass123")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(adminUser, UserRoles.Admin)).Succeeded);
        }

        var adminToken = await AuthFlowTests.Login(client, "admin@example.test", "Admin!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);

        var adminResponse = await client.PostAsync("/api/v1/teacher/classes", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Forbidden, adminResponse.StatusCode);
    }

    [Fact]
    public async Task Teacher_creates_class_offering_successfully_with_draft_status()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "teacher1@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var payload = new CreateClassOfferingRequest(
            Title: "GCE A/L Biology Complete Theory",
            Description: "Complete syllabus coverage with past paper discussions.",
            Grade: 12,
            Medium: "Tamil",
            SubjectIds: [BiologyId]
        );

        var response = await client.PostAsync("/api/v1/teacher/classes", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // Check no-store headers
        Assert.True(response.Headers.CacheControl?.NoStore);

        var result = await response.Content.ReadFromJsonAsync<ClassOfferingResponse>();
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.Id);
        Assert.NotEqual(Guid.Empty, result.TeacherProfileId);
        Assert.Equal("GCE A/L Biology Complete Theory", result.Title);
        Assert.Equal("Complete syllabus coverage with past paper discussions.", result.Description);
        Assert.Equal(12, result.Grade);
        Assert.Equal("Tamil", result.Medium);
        Assert.Equal("Draft", result.Status);
        Assert.Single(result.SubjectIds);
        Assert.Equal(BiologyId, result.SubjectIds[0]);
        Assert.Null(result.UpdatedAtUtc);
        Assert.True(result.CreatedAtUtc > DateTimeOffset.UtcNow.AddMinutes(-5));

        // Verify in database
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var persisted = await db.ClassOfferings
            .Include(c => c.ClassSubjects)
            .FirstOrDefaultAsync(c => c.Id == result.Id);

        Assert.NotNull(persisted);
        Assert.Equal(result.TeacherProfileId, persisted.TeacherProfileId);
        Assert.Equal(ClassStatus.Draft, persisted.Status);
        Assert.Equal("Tamil", persisted.Medium);
        Assert.Equal(12, persisted.Grade);
        Assert.Single(persisted.ClassSubjects);
        Assert.Equal(BiologyId, persisted.ClassSubjects.First().SubjectId);
    }

    [Fact]
    public async Task Persisted_records_link_correct_teacher_and_multiple_subjects_atomically()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "teacher2@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var payload = new CreateClassOfferingRequest(
            Title: "Combined Science Masterclass",
            Description: "Covering both Biology and Chemistry for advanced learners.",
            Grade: 13,
            Medium: "English",
            SubjectIds: [BiologyId, ChemistryId]
        );

        var response = await client.PostAsync("/api/v1/teacher/classes", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<ClassOfferingResponse>();
        Assert.NotNull(result);
        Assert.Equal(2, result.SubjectIds.Length);
        Assert.Contains(BiologyId, result.SubjectIds);
        Assert.Contains(ChemistryId, result.SubjectIds);

        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var classOffering = await db.ClassOfferings
            .Include(c => c.ClassSubjects)
            .FirstOrDefaultAsync(c => c.Id == result.Id);

        Assert.NotNull(classOffering);
        Assert.Equal(2, classOffering.ClassSubjects.Count);
        Assert.True(classOffering.ClassSubjects.All(cs => cs.ClassOfferingId == classOffering.Id));
    }

    [Fact]
    public async Task Client_cannot_override_teacher_ownership()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "legit-teacher@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var victimTeacherId = Guid.NewGuid();
        // Client attempts to inject teacherProfileId
        var rawJsonWithTeacher = $$"""
        {
            "title": "Hacked Class Title",
            "description": "Attempting to assign class to another teacher",
            "grade": 12,
            "medium": "Tamil",
            "subjectIds": ["{{BiologyId}}"],
            "teacherProfileId": "{{victimTeacherId}}"
        }
        """;

        var response = await client.PostAsync("/api/v1/teacher/classes", CreateRawJson(rawJsonWithTeacher));
        // System.Text.Json Disallow unmapped members rejects unmapped property
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Client_cannot_override_status_or_price()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "price-teacher@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        // 1. Attempting to pass status
        var statusPayload = $$"""
        {
            "title": "Class with status override",
            "description": "Attempting to publish directly",
            "grade": 12,
            "medium": "Tamil",
            "subjectIds": ["{{BiologyId}}"],
            "status": "Published"
        }
        """;

        var statusResponse = await client.PostAsync("/api/v1/teacher/classes", CreateRawJson(statusPayload));
        Assert.Equal(HttpStatusCode.BadRequest, statusResponse.StatusCode);

        // 2. Attempting to pass price
        var pricePayload = $$"""
        {
            "title": "Class with price override",
            "description": "Attempting to set price directly",
            "grade": 12,
            "medium": "Tamil",
            "subjectIds": ["{{BiologyId}}"],
            "price": 5000.00
        }
        """;

        var priceResponse = await client.PostAsync("/api/v1/teacher/classes", CreateRawJson(pricePayload));
        Assert.Equal(HttpStatusCode.BadRequest, priceResponse.StatusCode);

        // 3. Attempting to pass hourlyRate
        var hourlyPayload = $$"""
        {
            "title": "Class with hourlyRate override",
            "description": "Attempting to set hourly rate",
            "grade": 12,
            "medium": "Tamil",
            "subjectIds": ["{{BiologyId}}"],
            "hourlyRate": 1500.00
        }
        """;

        var hourlyResponse = await client.PostAsync("/api/v1/teacher/classes", CreateRawJson(hourlyPayload));
        Assert.Equal(HttpStatusCode.BadRequest, hourlyResponse.StatusCode);
    }

    [Theory]
    [InlineData("", "Valid description", 12, "Tamil")] // Missing title
    [InlineData("   ", "Valid description", 12, "Tamil")] // Whitespace title
    [InlineData("Valid Title", "", 12, "Tamil")] // Missing description
    [InlineData("Valid Title", "   ", 12, "Tamil")] // Whitespace description
    [InlineData("Valid Title", "Valid description", 11, "Tamil")] // Unsupported grade 11
    [InlineData("Valid Title", "Valid description", 14, "Tamil")] // Unsupported grade 14
    [InlineData("Valid Title", "Valid description", 12, "French")] // Unsupported medium
    [InlineData("Valid Title", "Valid description", 12, "")] // Empty medium
    public async Task Validation_failures_return_400(
        string title, string description, int grade, string medium)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, $"val-{Guid.NewGuid():N}@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var payload = new CreateClassOfferingRequest(
            Title: title,
            Description: description,
            Grade: grade,
            Medium: medium,
            SubjectIds: [BiologyId]
        );

        var response = await client.PostAsync("/api/v1/teacher/classes", CreateJson(payload));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Title_exceeding_200_chars_returns_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "toolongtitle@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var longTitle = new string('A', 201);
        var payload = new CreateClassOfferingRequest(
            Title: longTitle,
            Description: "Valid description",
            Grade: 12,
            Medium: "Tamil",
            SubjectIds: [BiologyId]
        );

        var response = await client.PostAsync("/api/v1/teacher/classes", CreateJson(payload));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Description_exceeding_2000_chars_returns_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "toolongdesc@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var longDesc = new string('B', 2001);
        var payload = new CreateClassOfferingRequest(
            Title: "Valid Title",
            Description: longDesc,
            Grade: 12,
            Medium: "Tamil",
            SubjectIds: [BiologyId]
        );

        var response = await client.PostAsync("/api/v1/teacher/classes", CreateJson(payload));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Subject_validation_rules_are_enforced()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "subjectval@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        // 1. Empty subjectIds array
        var emptySubjects = new CreateClassOfferingRequest("Valid Title", "Valid desc", 12, "Tamil", []);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/teacher/classes", CreateJson(emptySubjects))).StatusCode);

        // 2. Duplicate subjectIds
        var duplicateSubjects = new CreateClassOfferingRequest("Valid Title", "Valid desc", 12, "Tamil", [BiologyId, BiologyId]);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/teacher/classes", CreateJson(duplicateSubjects))).StatusCode);

        // 3. SubjectId contains Guid.Empty
        var emptyGuid = new CreateClassOfferingRequest("Valid Title", "Valid desc", 12, "Tamil", [Guid.Empty]);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/teacher/classes", CreateJson(emptyGuid))).StatusCode);

        // 4. Nonexistent subject
        var nonexistentSubject = new CreateClassOfferingRequest("Valid Title", "Valid desc", 12, "Tamil", [Guid.NewGuid()]);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/teacher/classes", CreateJson(nonexistentSubject))).StatusCode);

        // 5. Subject without current syllabus (Physics has no seeded syllabus in SeedSyllabusesAsync)
        var noSyllabusSubject = new CreateClassOfferingRequest("Valid Title", "Valid desc", 12, "Tamil", [PhysicsId]);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/teacher/classes", CreateJson(noSyllabusSubject))).StatusCode);
    }

    [Fact]
    public async Task Inactive_subject_returns_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "inactivesubject@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        // Deactivate Biology
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var bio = await db.Subjects.SingleAsync(s => s.Id == BiologyId);
            bio.IsActive = false;
            await db.SaveChangesAsync();
        }

        var payload = new CreateClassOfferingRequest("Valid Title", "Valid desc", 12, "Tamil", [BiologyId]);
        var response = await client.PostAsync("/api/v1/teacher/classes", CreateJson(payload));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Missing_teacher_profile_revokes_approved_access()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "missingprofile@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        // Delete teacher profile record
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync();
            db.TeacherProfiles.Remove(profile);
            await db.SaveChangesAsync();
        }

        var payload = new CreateClassOfferingRequest("Valid Title", "Valid desc", 12, "Tamil", [BiologyId]);
        var response = await client.PostAsync("/api/v1/teacher/classes", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
