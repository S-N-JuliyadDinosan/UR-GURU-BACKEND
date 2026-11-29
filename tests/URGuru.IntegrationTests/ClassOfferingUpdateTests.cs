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

public sealed class ClassOfferingUpdateTests
{
    private static readonly Guid BiologyId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid ChemistryId = Guid.Parse("66666666-6666-6666-6666-666666666662");
    private static readonly Guid PhysicsId = Guid.Parse("66666666-6666-6666-6666-666666666663"); // No current syllabus seeded
    private static readonly Guid BioSyllabusId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid ChemSyllabusId = Guid.Parse("22222222-3333-4444-5555-666666666666");

    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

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
        string headline = "Experienced Science Teacher")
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

    private static async Task<ClassOffering> CreateDraftClassAsync(
        AuthFlowTests.AuthHost host,
        Guid teacherProfileId,
        string title = "Original Title",
        string description = "Original Description",
        int grade = 12,
        string medium = "Tamil",
        params Guid[] subjectIds)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var classOffering = new ClassOffering
        {
            Id = Guid.NewGuid(),
            TeacherProfileId = teacherProfileId,
            Title = title,
            Description = description,
            Grade = grade,
            Medium = medium,
            Status = ClassStatus.Draft,
            CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-1)
        };

        foreach (var subId in subjectIds.Length > 0 ? subjectIds : [BiologyId])
        {
            classOffering.ClassSubjects.Add(new ClassSubject
            {
                ClassOfferingId = classOffering.Id,
                SubjectId = subId
            });
        }

        db.ClassOfferings.Add(classOffering);
        await db.SaveChangesAsync();
        return classOffering;
    }

    [Fact]
    public async Task Anonymous_request_returns_401()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var response = await client.PatchAsync($"/api/v1/teacher/classes/{Guid.NewGuid()}", CreateRawJson("{\"title\":\"New Title\"}"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Non_teacher_roles_return_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        // 1. Student access
        await AuthFlowTests.RegisterAndVerify(client, host, "student-patch@example.test");
        var studentToken = await AuthFlowTests.Login(client, "student-patch@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);

        var studentResponse = await client.PatchAsync($"/api/v1/teacher/classes/{Guid.NewGuid()}", CreateRawJson("{\"title\":\"New Title\"}"));
        Assert.Equal(HttpStatusCode.Forbidden, studentResponse.StatusCode);

        // 2. Admin access without Teacher role
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var adminUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "admin-patch@example.test",
                Email = "admin-patch@example.test",
                FullName = "System Admin",
                EmailConfirmed = true,
                IsActive = true,
                SecurityStamp = Guid.NewGuid().ToString()
            };
            Assert.True((await userManager.CreateAsync(adminUser, "Admin!Pass123")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(adminUser, UserRoles.Admin)).Succeeded);
        }

        var adminToken = await AuthFlowTests.Login(client, "admin-patch@example.test", "Admin!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);

        var adminResponse = await client.PatchAsync($"/api/v1/teacher/classes/{Guid.NewGuid()}", CreateRawJson("{\"title\":\"New Title\"}"));
        Assert.Equal(HttpStatusCode.Forbidden, adminResponse.StatusCode);
    }

    [Fact]
    public async Task Missing_teacher_profile_revokes_approved_access()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "noprofile-patch@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        // Remove TeacherProfile record
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync();
            db.TeacherProfiles.Remove(profile);
            await db.SaveChangesAsync();
        }

        var response = await client.PatchAsync($"/api/v1/teacher/classes/{Guid.NewGuid()}", CreateRawJson("{\"title\":\"New Title\"}"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Nonexistent_class_id_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "nonexistent@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var response = await client.PatchAsync($"/api/v1/teacher/classes/{Guid.NewGuid()}", CreateRawJson("{\"title\":\"New Title\"}"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Another_teachers_class_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var clientA = CreateClient(host);
        using var clientB = CreateClient(host);

        var tokenA = await RegisterTeacherAndLoginAsync(clientA, host, "teacherA@example.test", nic: "911111111V");
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var tokenB = await RegisterTeacherAndLoginAsync(clientB, host, "teacherB@example.test", nic: "922222222V");
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);

        Guid profileAId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileAId = (await db.TeacherProfiles.FirstAsync(p => p.NicNumber == "911111111V")).Id;
        }

        var classA = await CreateDraftClassAsync(host, profileAId, title: "Teacher A Class");

        // Teacher B attempts to PATCH Teacher A's class
        var response = await clientB.PatchAsync($"/api/v1/teacher/classes/{classA.Id}", CreateRawJson("{\"title\":\"Hijacked Title\"}"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        // Verify Class A was not modified
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var unchanged = await db.ClassOfferings.SingleAsync(c => c.Id == classA.Id);
            Assert.Equal("Teacher A Class", unchanged.Title);
        }
    }

    [Fact]
    public async Task Successful_single_field_edit_preserves_omitted_fields()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "singlefield@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;
        }

        var classOffering = await CreateDraftClassAsync(host, profileId,
            title: "Original Title",
            description: "Original Description",
            grade: 12,
            medium: "Tamil",
            subjectIds: [BiologyId]);

        // Edit title only
        var response = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson("{\"title\":\"Updated Title\"}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Verify cache headers
        Assert.True(response.Headers.CacheControl?.NoStore);

        var result = await response.Content.ReadFromJsonAsync<ClassOfferingResponse>();
        Assert.NotNull(result);
        Assert.Equal("Updated Title", result.Title);
        Assert.Equal("Original Description", result.Description); // Preserved
        Assert.Equal(12, result.Grade); // Preserved
        Assert.Equal("Tamil", result.Medium); // Preserved
        Assert.Equal("Draft", result.Status); // Preserved
        Assert.Single(result.SubjectIds);
        Assert.Equal(BiologyId, result.SubjectIds[0]); // Preserved
        Assert.NotNull(result.UpdatedAtUtc); // Set on change
    }

    [Fact]
    public async Task Multiple_field_update_and_atomic_subject_replacement()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "multifield@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;
        }

        var classOffering = await CreateDraftClassAsync(host, profileId,
            title: "Original Title",
            description: "Original Description",
            grade: 12,
            medium: "Tamil",
            subjectIds: [BiologyId]);

        // Update title, grade, medium, and subjectIds to Chemistry
        var updatePayload = $$"""
        {
            "title": "Advanced Chemistry 2026",
            "description": "Updated chemistry syllabus for Grade 13 English medium",
            "grade": 13,
            "medium": "English",
            "subjectIds": ["{{ChemistryId}}"]
        }
        """;

        var response = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson(updatePayload));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<ClassOfferingResponse>();
        Assert.NotNull(result);
        Assert.Equal("Advanced Chemistry 2026", result.Title);
        Assert.Equal("Updated chemistry syllabus for Grade 13 English medium", result.Description);
        Assert.Equal(13, result.Grade);
        Assert.Equal("English", result.Medium);
        Assert.Single(result.SubjectIds);
        Assert.Equal(ChemistryId, result.SubjectIds[0]);

        // Verify in database
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var persisted = await db.ClassOfferings
                .Include(c => c.ClassSubjects)
                .SingleAsync(c => c.Id == classOffering.Id);

            Assert.Equal("Advanced Chemistry 2026", persisted.Title);
            Assert.Equal(13, persisted.Grade);
            Assert.Equal("English", persisted.Medium);
            Assert.Single(persisted.ClassSubjects);
            Assert.Equal(ChemistryId, persisted.ClassSubjects.First().SubjectId);
        }
    }

    [Theory]
    [InlineData("{\"title\": null}")]
    [InlineData("{\"description\": null}")]
    [InlineData("{\"grade\": null}")]
    [InlineData("{\"medium\": null}")]
    [InlineData("{\"subjectIds\": null}")]
    public async Task Explicit_null_fields_fail_validation_with_400(string json)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, $"nulltest-{Guid.NewGuid():N}@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;
        }

        var classOffering = await CreateDraftClassAsync(host, profileId);

        var response = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson(json));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Empty_update_body_returns_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "emptybody@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;
        }

        var classOffering = await CreateDraftClassAsync(host, profileId);

        var response = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson("{}"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("{\"price\": 5000.00}")]
    [InlineData("{\"hourlyRate\": 1000.00}")]
    [InlineData("{\"status\": \"Published\"}")]
    [InlineData("{\"status\": \"Archived\"}")]
    [InlineData("{\"teacherProfileId\": \"e2808c4a-67a3-41bb-92e1-4560737a4c79\"}")]
    [InlineData("{\"id\": \"e2808c4a-67a3-41bb-92e1-4560737a4c79\"}")]
    [InlineData("{\"createdAtUtc\": \"2026-01-01T00:00:00Z\"}")]
    [InlineData("{\"unknownField\": \"value\"}")]
    public async Task Unknown_and_forbidden_properties_are_rejected_with_400(string json)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, $"unsupported-{Guid.NewGuid():N}@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;
        }

        var classOffering = await CreateDraftClassAsync(host, profileId);

        var response = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson(json));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("{\"title\": \"\"}")]
    [InlineData("{\"title\": \"   \"}")]
    [InlineData("{\"description\": \"\"}")]
    [InlineData("{\"description\": \"   \"}")]
    [InlineData("{\"grade\": 11}")]
    [InlineData("{\"grade\": 14}")]
    [InlineData("{\"medium\": \"French\"}")]
    [InlineData("{\"medium\": \"\"}")]
    [InlineData("{\"subjectIds\": []}")]
    public async Task Invalid_field_values_fail_validation_with_400(string json)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, $"invalidfields-{Guid.NewGuid():N}@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;
        }

        var classOffering = await CreateDraftClassAsync(host, profileId);

        var response = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson(json));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Ineligible_and_duplicate_subjects_fail_validation()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "subjectineligible@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;
        }

        var classOffering = await CreateDraftClassAsync(host, profileId);

        // 1. Duplicate subjects
        var dupJson = $$"""{"subjectIds": ["{{BiologyId}}", "{{BiologyId}}"]}""";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson(dupJson))).StatusCode);

        // 2. Empty GUID subject
        var emptyGuidJson = $$"""{"subjectIds": ["{{Guid.Empty}}"]}""";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson(emptyGuidJson))).StatusCode);

        // 3. Nonexistent subject
        var nonexistentJson = $$"""{"subjectIds": ["{{Guid.NewGuid()}}"]}""";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson(nonexistentJson))).StatusCode);

        // 4. Subject without current syllabus (Physics)
        var noSyllabusJson = $$"""{"subjectIds": ["{{PhysicsId}}"]}""";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson(noSyllabusJson))).StatusCode);
    }

    [Fact]
    public async Task Failed_updates_leave_persisted_data_unchanged()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "atomictest@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;
        }

        var classOffering = await CreateDraftClassAsync(host, profileId, title: "Original Title", grade: 12);

        // Attempt invalid patch (valid title with invalid grade)
        var invalidPayload = "{\"title\": \"Should Not Save\", \"grade\": 99}";
        var response = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson(invalidPayload));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // Verify database data is completely untouched
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var persisted = await db.ClassOfferings.SingleAsync(c => c.Id == classOffering.Id);
            Assert.Equal("Original Title", persisted.Title);
            Assert.Equal(12, persisted.Grade);
        }
    }

    [Fact]
    public async Task Editing_non_draft_class_returns_409_conflict()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "lifecycle@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;

            var publishedClass = new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = profileId,
                Title = "Published Class",
                Description = "Desc",
                Grade = 12,
                Medium = "Tamil",
                Status = ClassStatus.Published,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            publishedClass.ClassSubjects.Add(new ClassSubject { ClassOfferingId = publishedClass.Id, SubjectId = BiologyId });

            var archivedClass = new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = profileId,
                Title = "Archived Class",
                Description = "Desc",
                Grade = 12,
                Medium = "Tamil",
                Status = ClassStatus.Archived,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            archivedClass.ClassSubjects.Add(new ClassSubject { ClassOfferingId = archivedClass.Id, SubjectId = BiologyId });

            db.ClassOfferings.AddRange(publishedClass, archivedClass);
            await db.SaveChangesAsync();

            // 1. Edit published class -> 409 Conflict
            var pubRes = await client.PatchAsync($"/api/v1/teacher/classes/{publishedClass.Id}", CreateRawJson("{\"title\":\"New Title\"}"));
            Assert.Equal(HttpStatusCode.Conflict, pubRes.StatusCode);

            // 2. Edit archived class -> 409 Conflict
            var archRes = await client.PatchAsync($"/api/v1/teacher/classes/{archivedClass.Id}", CreateRawJson("{\"title\":\"New Title\"}"));
            Assert.Equal(HttpStatusCode.Conflict, archRes.StatusCode);
        }
    }

    [Fact]
    public async Task Editing_academic_fields_with_active_enrollments_returns_409_conflict()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "enrollmentguard@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;
        }

        var classOffering = await CreateDraftClassAsync(host, profileId);

        // Add a batch with an active enrollment
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var batch = new ClassBatch
            {
                Id = Guid.NewGuid(),
                ClassOfferingId = classOffering.Id,
                BatchName = "Batch 1",
                Capacity = 20,
                Status = BatchStatus.Draft,
                StartsOn = DateOnly.FromDateTime(DateTime.UtcNow),
                EndsOn = DateOnly.FromDateTime(DateTime.UtcNow.AddMonths(1))
            };
            db.ClassBatches.Add(batch);

            var enrollment = new Enrollment
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                StudentId = Guid.NewGuid(),
                Status = EnrollmentStatus.Active,
                EnrolledAtUtc = DateTimeOffset.UtcNow
            };
            db.Enrollments.Add(enrollment);
            await db.SaveChangesAsync();
        }

        // 1. Editing title is allowed (non-academic change)
        var titleRes = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson("{\"title\":\"Safe Title Edit\"}"));
        Assert.Equal(HttpStatusCode.OK, titleRes.StatusCode);

        // 2. Editing grade returns 409 Conflict
        var gradeRes = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson("{\"grade\":13}"));
        Assert.Equal(HttpStatusCode.Conflict, gradeRes.StatusCode);

        // 3. Editing medium returns 409 Conflict
        var medRes = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson("{\"medium\":\"English\"}"));
        Assert.Equal(HttpStatusCode.Conflict, medRes.StatusCode);

        // 4. Editing subjects returns 409 Conflict
        var subRes = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson($$"""{"subjectIds":["{{ChemistryId}}"]}"""));
        Assert.Equal(HttpStatusCode.Conflict, subRes.StatusCode);
    }

    [Fact]
    public async Task Identical_retry_creates_no_duplicate_links_and_preserves_updated_at()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "idempotent@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid profileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            profileId = (await db.TeacherProfiles.SingleAsync()).Id;
        }

        var classOffering = await CreateDraftClassAsync(host, profileId, title: "Original Title", subjectIds: [BiologyId]);

        // First edit: change title
        var res1 = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson("{\"title\":\"Updated Once\"}"));
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        var dto1 = await res1.Content.ReadFromJsonAsync<ClassOfferingResponse>();
        Assert.NotNull(dto1?.UpdatedAtUtc);

        // Second identical retry: send the exact same title and existing subjectIds
        var retryPayload = $$"""{"title":"Updated Once", "subjectIds":["{{BiologyId}}"]}""";
        var res2 = await client.PatchAsync($"/api/v1/teacher/classes/{classOffering.Id}", CreateRawJson(retryPayload));
        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        var dto2 = await res2.Content.ReadFromJsonAsync<ClassOfferingResponse>();

        // Verify UpdatedAtUtc did not change on identical retry
        Assert.Equal(dto1.UpdatedAtUtc, dto2?.UpdatedAtUtc);

        // Verify ClassSubjects count is still exactly 1 (no duplicates)
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var count = await db.ClassSubjects.CountAsync(cs => cs.ClassOfferingId == classOffering.Id);
            Assert.Equal(1, count);
        }
    }
}
