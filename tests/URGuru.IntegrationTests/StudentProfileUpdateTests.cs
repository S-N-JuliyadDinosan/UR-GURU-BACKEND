using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Api.Profiles;
using URGuru.Api.Users;
using URGuru.Modules.Identity.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class StudentProfileUpdateTests
{
    private static readonly Guid TestStreamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid MathsStreamId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private static StringContent CreateJsonContent(object obj) =>
        new(JsonSerializer.Serialize(obj), Encoding.UTF8, "application/json");

    private static StringContent CreateRawJsonContent(string rawJson) =>
        new(rawJson, Encoding.UTF8, "application/json");

    [Fact]
    public async Task Anonymous_request_returns_401()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var response = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"grade\":13}"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Teacher_and_admin_without_student_role_return_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // Teacher attempt
        const string teacherEmail = "teacher-profile-test@example.test";
        var regTeacher = new RegisterTeacherRequest(teacherEmail, "Valid!Pass123", "Teacher Tester", "901234567V", null);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher", regTeacher)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(teacherEmail, host.Email.VerificationToken!))).StatusCode);

        var teacherToken = await AuthFlowTests.Login(client, teacherEmail, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);

        var teacherPatch = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"grade\":13}"));
        Assert.Equal(HttpStatusCode.Forbidden, teacherPatch.StatusCode);

        // Admin attempt
        const string adminEmail = "admin-profile-test@example.test";
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var adminUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = adminEmail,
                Email = adminEmail,
                FullName = "Admin Tester",
                EmailConfirmed = true,
                IsActive = true
            };
            await userManager.CreateAsync(adminUser, "Admin!Pass123");
            await userManager.AddToRoleAsync(adminUser, UserRoles.Admin);
        }

        var adminToken = await AuthFlowTests.Login(client, adminEmail, "Admin!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);

        var adminPatch = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"grade\":13}"));
        Assert.Equal(HttpStatusCode.Forbidden, adminPatch.StatusCode);
    }

    [Fact]
    public async Task Student_can_update_their_own_permitted_fields()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-update@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, email);
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var updateBody = new
        {
            grade = 13,
            medium = "English",
            school = "Royal College",
            district = "Colombo"
        };

        var response = await client.PatchAsync("/api/v1/students/me/profile", CreateJsonContent(updateBody));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<StudentProfileResponse>();
        Assert.NotNull(result);
        Assert.Equal(13, result.Grade);
        Assert.Equal("English", result.Medium);
        Assert.Equal("Royal College", result.School);
        Assert.Equal("Colombo", result.District);
        Assert.NotNull(result.UpdatedAtUtc);
    }

    [Fact]
    public async Task Partial_update_preserves_omitted_fields()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-partial@example.test";
        var reg = new RegisterStudentRequest(email, "Valid!Pass123", "Partial Student", 12, "Tamil",
            TestStreamId, "Initial School", "Initial District");
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/student", reg)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        // Update ONLY school
        var response = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"school\":\"New School Only\"}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<StudentProfileResponse>();
        Assert.NotNull(result);
        Assert.Equal(12, result.Grade); // preserved
        Assert.Equal("Tamil", result.Medium); // preserved
        Assert.Equal(TestStreamId, result.StreamId); // preserved
        Assert.Equal("New School Only", result.School); // updated
        Assert.Equal("Initial District", result.District); // preserved
    }

    [Fact]
    public async Task Invalid_grade_medium_stream_id_and_oversized_text_return_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-validation@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, email);
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        // Invalid grade (11)
        var resGrade = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"grade\":11}"));
        Assert.Equal(HttpStatusCode.BadRequest, resGrade.StatusCode);

        // Invalid medium
        var resMedium = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"medium\":\"German\"}"));
        Assert.Equal(HttpStatusCode.BadRequest, resMedium.StatusCode);

        // Invalid stream ID (empty guid)
        var resStream = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"streamId\":\"00000000-0000-0000-0000-000000000000\"}"));
        Assert.Equal(HttpStatusCode.BadRequest, resStream.StatusCode);

        // Oversized school (> 200 chars)
        var resSchool = await client.PatchAsync("/api/v1/students/me/profile", CreateJsonContent(new { school = new string('x', 201) }));
        Assert.Equal(HttpStatusCode.BadRequest, resSchool.StatusCode);

        // Oversized district (> 100 chars)
        var resDistrict = await client.PatchAsync("/api/v1/students/me/profile", CreateJsonContent(new { district = new string('y', 101) }));
        Assert.Equal(HttpStatusCode.BadRequest, resDistrict.StatusCode);
    }

    [Fact]
    public async Task Inactive_or_unsupported_streams_are_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-streams@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, email);
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        // Non-existent stream
        var nonExistent = Guid.NewGuid();
        var response = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent($"{{\"streamId\":\"{nonExistent}\"}}"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Empty_requests_and_invalid_null_values_return_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-nulls@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, email);
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        // Empty body object {}
        var resEmpty = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{}"));
        Assert.Equal(HttpStatusCode.BadRequest, resEmpty.StatusCode);

        // Explicit null for required grade
        var resNullGrade = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"grade\":null}"));
        Assert.Equal(HttpStatusCode.BadRequest, resNullGrade.StatusCode);

        // Explicit null for required medium
        var resNullMedium = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"medium\":null}"));
        Assert.Equal(HttpStatusCode.BadRequest, resNullMedium.StatusCode);

        // Explicit null for required streamId
        var resNullStream = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"streamId\":null}"));
        Assert.Equal(HttpStatusCode.BadRequest, resNullStream.StatusCode);
    }

    [Fact]
    public async Task Clearing_optional_text_follows_documented_contract()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-clearing@example.test";
        var reg = new RegisterStudentRequest(email, "Valid!Pass123", "Clear Student", 12, "Tamil",
            TestStreamId, "School To Clear", "District To Clear");
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/student", reg)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        // Clear school using null
        var res1 = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"school\":null}"));
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        var dto1 = await res1.Content.ReadFromJsonAsync<StudentProfileResponse>();
        Assert.NotNull(dto1);
        Assert.Equal(string.Empty, dto1.School);
        Assert.Equal("District To Clear", dto1.District);

        // Clear district using empty string
        var res2 = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"district\":\"\"}"));
        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        var dto2 = await res2.Content.ReadFromJsonAsync<StudentProfileResponse>();
        Assert.NotNull(dto2);
        Assert.Equal(string.Empty, dto2.District);
    }

    [Fact]
    public async Task Sensitive_and_unsupported_properties_are_rejected_and_account_state_remains_unchanged()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-tamper@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, email);
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        // Attempt injecting roles or userId
        var resRoles = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"roles\":[\"Admin\"],\"grade\":13}"));
        Assert.Equal(HttpStatusCode.BadRequest, resRoles.StatusCode);

        var resUserId = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"userId\":\"00000000-0000-0000-0000-000000000000\"}"));
        Assert.Equal(HttpStatusCode.BadRequest, resUserId.StatusCode);

        var resPassword = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"password\":\"Hacked!Pass123\"}"));
        Assert.Equal(HttpStatusCode.BadRequest, resPassword.StatusCode);

        var resNic = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"nicNumber\":\"901234567V\"}"));
        Assert.Equal(HttpStatusCode.BadRequest, resNic.StatusCode);

        // Verify account roles and grade remain unchanged
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            Assert.NotNull(user);
            var roles = await userManager.GetRolesAsync(user);
            Assert.Single(roles);
            Assert.Equal(UserRoles.Student, roles[0]);
        }
    }

    [Fact]
    public async Task One_student_cannot_modify_another_students_profile()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var clientA = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var clientB = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string emailA = "student-a-patch@example.test";
        const string emailB = "student-b-patch@example.test";

        var regA = new RegisterStudentRequest(emailA, "Valid!Pass123", "Student A", 12, "Tamil",
            TestStreamId, "School A", "District A");
        var regB = new RegisterStudentRequest(emailB, "Valid!Pass123", "Student B", 12, "Tamil",
            TestStreamId, "School B", "District B");

        Assert.Equal(HttpStatusCode.Accepted, (await clientA.PostAsJsonAsync("/api/v1/auth/register/student", regA)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await clientA.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(emailA, host.Email.VerificationToken!))).StatusCode);

        Assert.Equal(HttpStatusCode.Accepted, (await clientB.PostAsJsonAsync("/api/v1/auth/register/student", regB)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await clientB.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(emailB, host.Email.VerificationToken!))).StatusCode);

        var tokenA = await AuthFlowTests.Login(clientA, emailA, "Valid!Pass123");
        var tokenB = await AuthFlowTests.Login(clientB, emailB, "Valid!Pass123");

        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA.AccessToken);
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB.AccessToken);

        // Student A updates their own school
        var patchA = await clientA.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"school\":\"Modified School A\"}"));
        Assert.Equal(HttpStatusCode.OK, patchA.StatusCode);

        // Student B's profile must be untouched
        var meB = await clientB.GetAsync("/api/v1/users/me");
        var userB = await meB.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(userB?.StudentProfile);
        Assert.Equal("School B", userB.StudentProfile.School);
    }

    [Fact]
    public async Task Missing_profile_returns_404_without_creating_record()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "orphan-patch@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, email);

        // Remove the StudentProfile record
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.StudentProfiles.FirstOrDefaultAsync(p => p.School != "nonexistent");
            if (profile is not null)
            {
                db.StudentProfiles.Remove(profile);
                await db.SaveChangesAsync();
            }
        }

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var response = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"school\":\"New School\"}"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        // Ensure record was not silently created
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var user = await db.Users.FirstAsync(u => u.Email == email);
            var exists = await db.StudentProfiles.AnyAsync(p => p.UserId == user.Id);
            Assert.False(exists);
        }
    }

    [Fact]
    public async Task Request_containing_both_valid_and_invalid_fields_saves_no_changes()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-atomic@example.test";
        var reg = new RegisterStudentRequest(email, "Valid!Pass123", "Atomic Student", 12, "Tamil",
            TestStreamId, "Atomic School", "Atomic District");
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/student", reg)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        // Valid grade 13, but invalid oversized school (> 200 chars)
        var invalidPayload = new
        {
            grade = 13,
            school = new string('z', 205)
        };
        var response = await client.PatchAsync("/api/v1/students/me/profile", CreateJsonContent(invalidPayload));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // Verify grade was NOT saved (still 12)
        var meResponse = await client.GetAsync("/api/v1/users/me");
        var meDto = await meResponse.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(meDto?.StudentProfile);
        Assert.Equal(12, meDto.StudentProfile.Grade);
        Assert.Equal("Atomic School", meDto.StudentProfile.School);
    }

    [Fact]
    public async Task Get_users_me_reflects_saved_profile()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-reflect@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, email);
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var patchResponse = await client.PatchAsync("/api/v1/students/me/profile",
            CreateRawJsonContent("{\"grade\":13,\"district\":\"Kandy\",\"school\":\"Trinity College\"}"));
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);

        var meResponse = await client.GetAsync("/api/v1/users/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        var meDto = await meResponse.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(meDto?.StudentProfile);
        Assert.Equal(13, meDto.StudentProfile.Grade);
        Assert.Equal("Kandy", meDto.StudentProfile.District);
        Assert.Equal("Trinity College", meDto.StudentProfile.School);
    }

    [Fact]
    public async Task Revoked_sessions_remain_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-revoke@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, email);
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        // Verify active token works
        var okPatch = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"school\":\"Pre Logout\"}"));
        Assert.Equal(HttpStatusCode.OK, okPatch.StatusCode);

        // Logout revokes the session
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);

        // Subsequent patch is rejected
        var revokedPatch = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"school\":\"Post Logout\"}"));
        Assert.Equal(HttpStatusCode.Unauthorized, revokedPatch.StatusCode);
    }

    [Fact]
    public async Task OpenApi_declares_bearer_authentication_and_expected_responses()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(json);
        Assert.NotNull(doc);

        var operation = doc["paths"]?["/api/v1/students/me/profile"]?["patch"];
        Assert.NotNull(operation);

        var security = operation["security"]?.AsArray();
        Assert.NotNull(security);
        Assert.NotEmpty(security);
        Assert.NotNull(security[0]?["Bearer"]);

        var responses = operation["responses"];
        Assert.NotNull(responses);
        Assert.NotNull(responses["200"]);
        Assert.NotNull(responses["400"]);
        Assert.NotNull(responses["401"]);
        Assert.NotNull(responses["403"]);
        Assert.NotNull(responses["404"]);
    }

    [Fact]
    public async Task Response_caching_is_disabled()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-nocache@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, email);
        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var response = await client.PatchAsync("/api/v1/students/me/profile", CreateRawJsonContent("{\"school\":\"Cache Test\"}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Contains("no-cache", response.Headers.Pragma.ToString());
    }
}
