using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Curriculum;
using URGuru.Api.Persistence;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class CurriculumTests
{
    internal static readonly Guid Bio = Guid.Parse("44444444-4444-4444-4444-444444444444");
    internal static readonly Guid Biology = Guid.Parse("66666666-6666-6666-6666-666666666661");
    internal static readonly Guid Chemistry = Guid.Parse("66666666-6666-6666-6666-666666666662");
    private static readonly Guid Maths = Guid.Parse("66666666-6666-6666-6666-666666666664");
    internal static readonly Guid Syllabus = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static HttpClient Client(AuthFlowTests.AuthHost host) => host.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    internal static async Task Seed(AuthFlowTests.AuthHost host)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        db.SyllabusVersions.AddRange(
            new SyllabusVersion { Id = Syllabus, SubjectId = Biology, VersionName = "Test syllabus", IsCurrent = true },
            new SyllabusVersion { Id = Guid.NewGuid(), SubjectId = Chemistry, VersionName = "Test chemistry", IsCurrent = true });
        db.Topics.AddRange(new Topic { Id = Guid.NewGuid(), SyllabusVersionId = Syllabus, Name = "Second", UnitNumber = 2 },
            new Topic { Id = Guid.NewGuid(), SyllabusVersionId = Syllabus, Name = "First", UnitNumber = 1 });
        await db.SaveChangesAsync();
    }

    internal static AcademicProfileRequest Request(params Guid[] ids) => new(12, "Tamil", Bio, ids);

    internal static async Task SignIn(HttpClient client, AuthFlowTests.AuthHost host, string email)
    {
        await AuthFlowTests.RegisterAndVerify(client, host, email);
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
    }

    [Theory]
    [InlineData("/api/v1/curriculum/streams")]
    [InlineData("/api/v1/curriculum/subjects")]
    [InlineData("/api/v1/curriculum/syllabuses")]
    [InlineData("/api/v1/curriculum/topics")]
    public async Task Catalog_requires_authentication(string route)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(route)).StatusCode);
    }

    [Fact]
    public async Task Catalog_lists_only_supported_available_data_and_orders_topics()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        await Seed(host);
        await SignIn(client, host, "catalog@example.test");
        var streams = await client.GetFromJsonAsync<StreamResponse[]>("/api/v1/curriculum/streams");
        Assert.Equal(new[] { "BIO", "MATHS" }, streams!.Select(s => s.Code));
        var subjects = await client.GetFromJsonAsync<SubjectResponse[]>($"/api/v1/curriculum/subjects?streamId={Bio}&grade=12&medium=Tamil");
        Assert.Equal(new[] { Biology, Chemistry }, subjects!.Select(s => s.Id));
        var syllabuses = await client.GetFromJsonAsync<SyllabusResponse[]>($"/api/v1/curriculum/syllabuses?subjectId={Biology}");
        Assert.Equal(Syllabus, Assert.Single(syllabuses!).Id);
        var topics = await client.GetFromJsonAsync<TopicResponse[]>($"/api/v1/curriculum/topics?subjectId={Biology}&syllabusVersionId={Syllabus}");
        Assert.Equal(new[] { "First", "Second" }, topics!.Select(t => t.Name));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/curriculum/topics?subjectId={Chemistry}&syllabusVersionId={Syllabus}")).StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/curriculum/subjects?streamId=bad&grade=12&medium=Tamil")]
    [InlineData("/api/v1/curriculum/subjects?streamId=44444444-4444-4444-4444-444444444444&grade=11&medium=Tamil")]
    [InlineData("/api/v1/curriculum/subjects?streamId=44444444-4444-4444-4444-444444444444&grade=12&medium=French")]
    [InlineData("/api/v1/curriculum/syllabuses")]
    [InlineData("/api/v1/curriculum/topics?subjectId=00000000-0000-0000-0000-000000000000&syllabusVersionId=00000000-0000-0000-0000-000000000000")]
    public async Task Invalid_filters_return_400(string route)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        await SignIn(client, host, "filters@example.test");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(route)).StatusCode);
    }

    [Fact]
    public async Task Academic_replacement_is_idempotent_owned_and_does_not_create_enrollment()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        await Seed(host);
        await AuthFlowTests.RegisterAndVerify(client, host, "other@example.test");
        await SignIn(client, host, "academic@example.test");
        var response = await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Biology, Chemistry));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var first = await response.Content.ReadFromJsonAsync<AcademicProfileResponse>();
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Biology, Chemistry))).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            Assert.Equal(2, await db.StudentSubjects.CountAsync());
            Assert.Empty(db.Enrollments);
            var selectedProfile = await db.StudentProfiles.SingleAsync(p => p.Id == db.StudentSubjects.First().StudentProfileId);
            Assert.Equal(first!.UpdatedAtUtc, selectedProfile.UpdatedAtUtc);
        }
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Chemistry))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync("/api/v1/students/me/profile", new { grade = 13 })).StatusCode);
        using var verify = host.Services.CreateScope();
        var database = verify.ServiceProvider.GetRequiredService<URGuruDbContext>();
        Assert.Equal(Chemistry, (await database.StudentSubjects.SingleAsync()).SubjectId);
        var mathsStream = Guid.Parse("55555555-5555-5555-5555-555555555555");
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile",
            new AcademicProfileRequest(13, "English", mathsStream, new[] { Chemistry }))).StatusCode);
        var me = JsonNode.Parse(await client.GetStringAsync("/api/v1/users/me"))!;
        Assert.Equal(13, me["studentProfile"]!["grade"]!.GetValue<int>());
        Assert.Equal("English", me["studentProfile"]!["medium"]!.GetValue<string>());
        Assert.Equal(mathsStream, me["studentProfile"]!["streamId"]!.GetValue<Guid>());
        var other = await database.StudentProfiles.AsNoTracking().SingleAsync(p => p.Grade == 12);
        Assert.False(await database.StudentSubjects.AnyAsync(s => s.StudentProfileId == other.Id));
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("duplicate")]
    [InlineData("wrongStream")]
    [InlineData("noSyllabus")]
    [InlineData("inactive")]
    public async Task Invalid_selections_do_not_save_changes(string failure)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        await Seed(host);
        await SignIn(client, host, "invalid-academic@example.test");
        if (failure == "inactive")
        {
            using var scope = host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            (await db.Subjects.SingleAsync(s => s.Id == Biology)).IsActive = false;
            await db.SaveChangesAsync();
        }
        var ids = failure switch { "empty" => Array.Empty<Guid>(), "duplicate" => new[] { Biology, Biology },
            "wrongStream" => new[] { Maths }, "noSyllabus" => new[] { Guid.Parse("66666666-6666-6666-6666-666666666663") }, _ => new[] { Biology } };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(ids) with { Grade = 13 })).StatusCode);
        using var check = host.Services.CreateScope();
        var database = check.ServiceProvider.GetRequiredService<URGuruDbContext>();
        Assert.Empty(database.StudentSubjects);
        Assert.Equal(12, (await database.StudentProfiles.SingleAsync()).Grade);
    }

    [Fact]
    public async Task Sensitive_fields_are_rejected_and_missing_profile_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        await Seed(host);
        await SignIn(client, host, "missing@example.test");
        using var content = new StringContent("{\"grade\":12,\"medium\":\"Tamil\",\"roles\":[\"Admin\"]}", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsync("/api/v1/students/me/academic-profile", content)).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            db.StudentProfiles.Remove(await db.StudentProfiles.SingleAsync());
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Biology))).StatusCode);
    }

    [Fact]
    public async Task Active_enrollment_blocks_changed_academic_selection()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        await Seed(host);
        await SignIn(client, host, "enrolled@example.test");
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Biology))).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            db.Enrollments.Add(new Enrollment { Id = Guid.NewGuid(), StudentId = (await db.StudentProfiles.SingleAsync()).Id,
                BatchId = Guid.NewGuid(), Status = EnrollmentStatus.Active });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Chemistry))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Biology))).StatusCode);
    }

    [Fact]
    public async Task Academic_requires_student_and_openapi_declares_security()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = Client(host);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Biology))).StatusCode);
        await SignIn(client, host, "role@example.test");
        using (var scope = host.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<URGuru.Modules.Identity.Domain.ApplicationUser>>();
            var user = (await manager.FindByEmailAsync("role@example.test"))!;
            await manager.RemoveFromRoleAsync(user, "Student");
            await manager.AddToRoleAsync(user, "Teacher");
        }
        var token = await AuthFlowTests.Login(client, "role@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Biology))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/curriculum/streams")).StatusCode);
        var spec = JsonNode.Parse(await client.GetStringAsync("/openapi/v1.json"))!;
        Assert.NotNull(spec["paths"]!["/api/v1/students/me/academic-profile"]!["put"]!["security"]);
        Assert.NotNull(spec["paths"]!["/api/v1/curriculum/streams"]!["get"]!["security"]);
    }

    [SqlServerFact]
    public async Task Sql_server_atomic_replacement_and_concurrent_retries()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("URGURU_TEST_SQLSERVER"))
        { InitialCatalog = "URGuru_CurriculumTests_" + Guid.NewGuid().ToString("N") };
        using var host = new AuthFlowTests.AuthHost(connection.ConnectionString);
        try
        {
            using var client = Client(host);
            await Seed(host);
            await SignIn(client, host, "sql-curriculum@example.test");
            Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Biology, Chemistry))).StatusCode);
            var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
                client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Chemistry))));
            foreach (var response in responses)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                response.Dispose();
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/v1/students/me/academic-profile", Request(Maths) with { Grade = 13 })).StatusCode);
            using var scope = host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            Assert.Equal(Chemistry, (await db.StudentSubjects.SingleAsync()).SubjectId);
            Assert.Equal(12, (await db.StudentProfiles.SingleAsync()).Grade);
            Assert.Empty(db.Enrollments);
        }
        finally
        {
            using var scope = host.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<URGuruDbContext>().Database.EnsureDeletedAsync();
        }
    }
}
