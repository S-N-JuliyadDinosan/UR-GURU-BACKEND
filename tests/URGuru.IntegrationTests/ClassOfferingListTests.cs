using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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

public sealed class ClassOfferingListTests
{
    private static readonly Guid BiologyId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid ChemistryId = Guid.Parse("66666666-6666-6666-6666-666666666662");
    private static readonly Guid BioSyllabusId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid ChemSyllabusId = Guid.Parse("22222222-3333-4444-5555-666666666666");

    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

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

    [Fact]
    public async Task Anonymous_request_returns_401()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var response = await client.GetAsync("/api/v1/teacher/classes");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Non_teacher_roles_return_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        // 1. Student access
        await AuthFlowTests.RegisterAndVerify(client, host, "student-list@example.test");
        var studentToken = await AuthFlowTests.Login(client, "student-list@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);

        var studentResponse = await client.GetAsync("/api/v1/teacher/classes");
        Assert.Equal(HttpStatusCode.Forbidden, studentResponse.StatusCode);

        // 2. Admin access without Teacher role
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var adminUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "admin-list@example.test",
                Email = "admin-list@example.test",
                FullName = "System Admin",
                EmailConfirmed = true,
                IsActive = true,
                SecurityStamp = Guid.NewGuid().ToString()
            };
            Assert.True((await userManager.CreateAsync(adminUser, "Admin!Pass123")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(adminUser, UserRoles.Admin)).Succeeded);
        }

        var adminToken = await AuthFlowTests.Login(client, "admin-list@example.test", "Admin!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);

        var adminResponse = await client.GetAsync("/api/v1/teacher/classes");
        Assert.Equal(HttpStatusCode.Forbidden, adminResponse.StatusCode);
    }

    [Fact]
    public async Task Missing_teacher_profile_revokes_approved_access()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "noprofile@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        // Remove TeacherProfile record
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync();
            db.TeacherProfiles.Remove(profile);
            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync("/api/v1/teacher/classes");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Teacher_with_no_classes_receives_200_and_empty_collection()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "noclasses@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var response = await client.GetAsync("/api/v1/teacher/classes");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Verify cache headers
        Assert.True(response.Headers.CacheControl?.NoStore);

        var result = await response.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(result);
        Assert.Empty(result.Items);
        Assert.Equal(1, result.Page);
        Assert.Equal(20, result.PageSize);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(0, result.TotalPages);
    }

    [Fact]
    public async Task Teacher_receives_own_classes_across_all_statuses()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "allstatuses@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        Guid teacherProfileId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            teacherProfileId = (await db.TeacherProfiles.SingleAsync()).Id;

            // Seed classes in Draft, Published, and Archived statuses
            var draftClass = new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = teacherProfileId,
                Title = "Draft Biology",
                Description = "Draft description",
                Grade = 12,
                Medium = "Tamil",
                Status = ClassStatus.Draft,
                CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-3)
            };
            draftClass.ClassSubjects.Add(new ClassSubject { ClassOfferingId = draftClass.Id, SubjectId = BiologyId });

            var publishedClass = new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = teacherProfileId,
                Title = "Published Chemistry",
                Description = "Published description",
                Grade = 13,
                Medium = "English",
                Status = ClassStatus.Published,
                CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-2)
            };
            publishedClass.ClassSubjects.Add(new ClassSubject { ClassOfferingId = publishedClass.Id, SubjectId = ChemistryId });

            var archivedClass = new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = teacherProfileId,
                Title = "Archived Science",
                Description = "Archived description",
                Grade = 12,
                Medium = "Sinhala",
                Status = ClassStatus.Archived,
                CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-1)
            };
            archivedClass.ClassSubjects.Add(new ClassSubject { ClassOfferingId = archivedClass.Id, SubjectId = BiologyId });

            db.ClassOfferings.AddRange(draftClass, publishedClass, archivedClass);
            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync("/api/v1/teacher/classes");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(result);
        Assert.Equal(3, result.TotalCount);
        Assert.Equal(3, result.Items.Count);

        var statuses = result.Items.Select(c => c.Status).ToList();
        Assert.Contains("Draft", statuses);
        Assert.Contains("Published", statuses);
        Assert.Contains("Archived", statuses);

        // Verify all classes belong to this teacher
        Assert.All(result.Items, c => Assert.Equal(teacherProfileId, c.TeacherProfileId));
    }

    [Fact]
    public async Task Another_teachers_classes_are_never_exposed()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var clientA = CreateClient(host);
        using var clientB = CreateClient(host);

        // Register Teacher A
        var tokenA = await RegisterTeacherAndLoginAsync(clientA, host, "teacherA@example.test", nic: "911111111V");
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        // Register Teacher B
        var tokenB = await RegisterTeacherAndLoginAsync(clientB, host, "teacherB@example.test", nic: "922222222V");
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);

        Guid profileAId, profileBId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profiles = await db.TeacherProfiles.ToListAsync();
            profileAId = profiles[0].Id;
            profileBId = profiles[1].Id;

            // Seed classes for Teacher A
            db.ClassOfferings.Add(new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = profileAId,
                Title = "Teacher A Class 1",
                Description = "Desc A1",
                Grade = 12,
                Medium = "Tamil",
                Status = ClassStatus.Draft,
                CreatedAtUtc = DateTimeOffset.UtcNow
            });
            db.ClassOfferings.Add(new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = profileAId,
                Title = "Teacher A Class 2",
                Description = "Desc A2",
                Grade = 13,
                Medium = "English",
                Status = ClassStatus.Published,
                CreatedAtUtc = DateTimeOffset.UtcNow
            });

            // Seed class for Teacher B
            db.ClassOfferings.Add(new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = profileBId,
                Title = "Teacher B Class 1",
                Description = "Desc B1",
                Grade = 12,
                Medium = "Tamil",
                Status = ClassStatus.Draft,
                CreatedAtUtc = DateTimeOffset.UtcNow
            });

            await db.SaveChangesAsync();
        }

        // Teacher A calls API
        var responseA = await clientA.GetAsync("/api/v1/teacher/classes");
        var resultA = await responseA.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(resultA);
        Assert.Equal(2, resultA.TotalCount);
        Assert.All(resultA.Items, c => Assert.Equal(profileAId, c.TeacherProfileId));

        // Teacher B calls API
        var responseB = await clientB.GetAsync("/api/v1/teacher/classes");
        var resultB = await responseB.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(resultB);
        Assert.Equal(1, resultB.TotalCount);
        Assert.All(resultB.Items, c => Assert.Equal(profileBId, c.TeacherProfileId));

        // Attempting to query with another teacher's profile ID in query string has no effect
        var hijackedResponse = await clientA.GetAsync($"/api/v1/teacher/classes?teacherProfileId={profileBId}&teacherId={profileBId}");
        var hijackedResult = await hijackedResponse.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(hijackedResult);
        Assert.Equal(2, hijackedResult.TotalCount);
        Assert.All(hijackedResult.Items, c => Assert.Equal(profileAId, c.TeacherProfileId));
    }

    [Fact]
    public async Task Deterministic_ordering_newest_first_with_id_tie_breaker()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "ordering@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var now = DateTimeOffset.UtcNow;
        var classOld = new ClassOffering
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Title = "Oldest Class",
            Description = "Created 2 hours ago",
            Grade = 12,
            Medium = "Tamil",
            Status = ClassStatus.Draft,
            CreatedAtUtc = now.AddHours(-2)
        };
        var classMid = new ClassOffering
        {
            Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
            Title = "Middle Class",
            Description = "Created 1 hour ago",
            Grade = 12,
            Medium = "Tamil",
            Status = ClassStatus.Draft,
            CreatedAtUtc = now.AddHours(-1)
        };
        var classNew = new ClassOffering
        {
            Id = Guid.Parse("33333333-3333-3333-3333-333333333333"),
            Title = "Newest Class",
            Description = "Created just now",
            Grade = 12,
            Medium = "Tamil",
            Status = ClassStatus.Draft,
            CreatedAtUtc = now
        };

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profileId = (await db.TeacherProfiles.SingleAsync()).Id;
            classOld.TeacherProfileId = profileId;
            classMid.TeacherProfileId = profileId;
            classNew.TeacherProfileId = profileId;

            db.ClassOfferings.AddRange(classOld, classMid, classNew);
            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync("/api/v1/teacher/classes");
        var result = await response.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(result);
        Assert.Equal(3, result.Items.Count);

        // Newest first
        Assert.Equal(classNew.Id, result.Items[0].Id);
        Assert.Equal(classMid.Id, result.Items[1].Id);
        Assert.Equal(classOld.Id, result.Items[2].Id);
    }

    [Fact]
    public async Task Pagination_works_correctly_with_page_and_pageSize()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "paging@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profileId = (await db.TeacherProfiles.SingleAsync()).Id;

            // Seed 5 classes
            for (int i = 1; i <= 5; i++)
            {
                db.ClassOfferings.Add(new ClassOffering
                {
                    Id = Guid.NewGuid(),
                    TeacherProfileId = profileId,
                    Title = $"Class {i}",
                    Description = $"Description {i}",
                    Grade = 12,
                    Medium = "Tamil",
                    Status = ClassStatus.Draft,
                    CreatedAtUtc = DateTimeOffset.UtcNow.AddMinutes(i)
                });
            }
            await db.SaveChangesAsync();
        }

        // Page 1 with pageSize 2 -> items 1, 2
        var resP1 = await client.GetAsync("/api/v1/teacher/classes?page=1&pageSize=2");
        var p1 = await resP1.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(p1);
        Assert.Equal(5, p1.TotalCount);
        Assert.Equal(3, p1.TotalPages);
        Assert.Equal(1, p1.Page);
        Assert.Equal(2, p1.PageSize);
        Assert.Equal(2, p1.Items.Count);

        // Page 2 with pageSize 2 -> items 3, 4
        var resP2 = await client.GetAsync("/api/v1/teacher/classes?page=2&pageSize=2");
        var p2 = await resP2.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(p2);
        Assert.Equal(2, p2.Items.Count);

        // Page 3 with pageSize 2 -> item 5
        var resP3 = await client.GetAsync("/api/v1/teacher/classes?page=3&pageSize=2");
        var p3 = await resP3.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(p3);
        Assert.Single(p3.Items);

        // Disjoint items across pages
        var allIds = p1.Items.Select(x => x.Id).Concat(p2.Items.Select(x => x.Id)).Concat(p3.Items.Select(x => x.Id)).ToList();
        Assert.Equal(5, allIds.Distinct().Count());
    }

    [Theory]
    [InlineData("page=0&pageSize=20")]
    [InlineData("page=-1&pageSize=20")]
    [InlineData("page=1&pageSize=0")]
    [InlineData("page=1&pageSize=-5")]
    [InlineData("page=1&pageSize=101")]
    [InlineData("status=InvalidStatus")]
    public async Task Invalid_query_parameters_return_400(string query)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, $"invalid-params-{Guid.NewGuid():N}@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var response = await client.GetAsync($"/api/v1/teacher/classes?{query}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Status_filtering_works_correctly()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "statusfilter@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profileId = (await db.TeacherProfiles.SingleAsync()).Id;

            db.ClassOfferings.Add(new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = profileId,
                Title = "Draft Class 1",
                Description = "D1",
                Grade = 12,
                Medium = "Tamil",
                Status = ClassStatus.Draft,
                CreatedAtUtc = DateTimeOffset.UtcNow
            });
            db.ClassOfferings.Add(new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = profileId,
                Title = "Published Class 1",
                Description = "P1",
                Grade = 12,
                Medium = "Tamil",
                Status = ClassStatus.Published,
                CreatedAtUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        // Filter Draft
        var draftRes = await client.GetAsync("/api/v1/teacher/classes?status=Draft");
        var draftResult = await draftRes.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(draftResult);
        Assert.Single(draftResult.Items);
        Assert.Equal("Draft", draftResult.Items[0].Status);

        // Filter Published
        var pubRes = await client.GetAsync("/api/v1/teacher/classes?status=Published");
        var pubResult = await pubRes.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(pubResult);
        Assert.Single(pubResult.Items);
        Assert.Equal("Published", pubResult.Items[0].Status);

        // Filter Archived (should be 0)
        var archRes = await client.GetAsync("/api/v1/teacher/classes?status=Archived");
        var archResult = await archRes.Content.ReadFromJsonAsync<PagedResult<ClassOfferingResponse>>();
        Assert.NotNull(archResult);
        Assert.Empty(archResult.Items);
        Assert.Equal(0, archResult.TotalCount);
    }
}
