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
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class TeacherProfileUpdateTests
{
    private static StringContent CreateJsonContent(object obj) =>
        new(JsonSerializer.Serialize(obj), Encoding.UTF8, "application/json");

    private static StringContent CreateRawJsonContent(string rawJson) =>
        new(rawJson, Encoding.UTF8, "application/json");

    private static async Task<string> RegisterVerifyLoginTeacher(
        HttpClient client,
        AuthFlowTests.AuthHost host,
        string email,
        string password = "Valid!Pass123",
        string nic = "901234567V",
        string headline = "Initial Headline")
    {
        var reg = new RegisterTeacherRequest(email, password, "Teacher Tester", nic, headline);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher", reg)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        var token = await AuthFlowTests.Login(client, email, password);
        return token.AccessToken;
    }

    [Fact]
    public async Task Anonymous_request_returns_401()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var response = await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"headline\":\"New Headline\"}"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Student_and_admin_without_teacher_role_return_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // Student attempt
        const string studentEmail = "student-caller@example.test";
        await AuthFlowTests.RegisterAndVerify(client, host, studentEmail);
        var studentToken = await AuthFlowTests.Login(client, studentEmail, "Valid!Pass123");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);
        var studentPatch = await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"headline\":\"New\"}"));
        Assert.Equal(HttpStatusCode.Forbidden, studentPatch.StatusCode);

        // Admin attempt
        const string adminEmail = "admin-teacher-patch@example.test";
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var adminUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = adminEmail,
                Email = adminEmail,
                FullName = "Admin Caller",
                EmailConfirmed = true,
                IsActive = true
            };
            await userManager.CreateAsync(adminUser, "Admin!Pass123");
            await userManager.AddToRoleAsync(adminUser, UserRoles.Admin);
        }

        var adminToken = await AuthFlowTests.Login(client, adminEmail, "Admin!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.AccessToken);
        var adminPatch = await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"headline\":\"New\"}"));
        Assert.Equal(HttpStatusCode.Forbidden, adminPatch.StatusCode);
    }

    [Fact]
    public async Task Teacher_updates_their_own_headline_and_bio()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-full-update@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new
        {
            headline = "Senior Physics Lecturer",
            bio = "Over 15 years teaching advanced level physics with distinction track record."
        };

        var response = await client.PatchAsync("/api/v1/teachers/me/profile", CreateJsonContent(payload));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<TeacherProfileResponse>();
        Assert.NotNull(result);
        Assert.Equal(payload.headline, result.Headline);
        Assert.Equal(payload.bio, result.Bio);
        Assert.NotNull(result.UpdatedAtUtc);
    }

    [Fact]
    public async Task Partial_update_preserves_omitted_fields()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-partial@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email, headline: "Original Headline");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // First set a bio
        await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"bio\":\"Original Bio\"}"));

        // Now partially update ONLY headline
        var patchResponse = await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"headline\":\"Updated Headline Only\"}"));
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);

        var result = await patchResponse.Content.ReadFromJsonAsync<TeacherProfileResponse>();
        Assert.NotNull(result);
        Assert.Equal("Updated Headline Only", result.Headline);
        Assert.Equal("Original Bio", result.Bio); // preserved
    }

    [Fact]
    public async Task Optional_text_clearing_follows_documented_contract()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-clear@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email, headline: "Headline To Clear");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"bio\":\"Bio To Clear\"}"));

        // Clear headline using null
        var res1 = await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"headline\":null}"));
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        var dto1 = await res1.Content.ReadFromJsonAsync<TeacherProfileResponse>();
        Assert.NotNull(dto1);
        Assert.Equal(string.Empty, dto1.Headline);
        Assert.Equal("Bio To Clear", dto1.Bio);

        // Clear bio using empty string
        var res2 = await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"bio\":\"\"}"));
        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        var dto2 = await res2.Content.ReadFromJsonAsync<TeacherProfileResponse>();
        Assert.NotNull(dto2);
        Assert.Equal(string.Empty, dto2.Bio);
    }

    [Fact]
    public async Task Empty_request_returns_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-empty@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{}"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Oversized_values_and_incorrect_JSON_types_return_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-oversized@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Oversized headline (> 200 chars)
        var resHeadline = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateJsonContent(new { headline = new string('h', 201) }));
        Assert.Equal(HttpStatusCode.BadRequest, resHeadline.StatusCode);

        // Oversized bio (> 2000 chars)
        var resBio = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateJsonContent(new { bio = new string('b', 2001) }));
        Assert.Equal(HttpStatusCode.BadRequest, resBio.StatusCode);

        // Incorrect type: number for headline
        var resNumHeadline = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"headline\":12345}"));
        Assert.Equal(HttpStatusCode.BadRequest, resNumHeadline.StatusCode);

        // Incorrect type: array for bio
        var resArrayBio = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"bio\":[\"not\",\"a\",\"string\"]}"));
        Assert.Equal(HttpStatusCode.BadRequest, resArrayBio.StatusCode);
    }

    [Fact]
    public async Task Unsupported_and_sensitive_properties_return_400_and_do_not_change_account_or_verification_state()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-tamper@example.test";
        const string initialNic = "901234567V";
        var token = await RegisterVerifyLoginTeacher(client, host, email, nic: initialNic);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Attempting to modify NIC number
        var resNic = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"nicNumber\":\"999999999V\",\"headline\":\"New\"}"));
        Assert.Equal(HttpStatusCode.BadRequest, resNic.StatusCode);

        // Attempting to auto-approve verification status
        var resStatus = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"verificationStatus\":\"Approved\",\"headline\":\"New\"}"));
        Assert.Equal(HttpStatusCode.BadRequest, resStatus.StatusCode);

        // Attempting to inject roles
        var resRoles = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"roles\":[\"Admin\"],\"headline\":\"New\"}"));
        Assert.Equal(HttpStatusCode.BadRequest, resRoles.StatusCode);

        // Attempting to inject user ID
        var resUserId = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"userId\":\"00000000-0000-0000-0000-000000000000\"}"));
        Assert.Equal(HttpStatusCode.BadRequest, resUserId.StatusCode);

        // Verify NIC and verification status in DB are completely untouched
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.FirstAsync(p => p.NicNumber == initialNic);
            Assert.Equal(VerificationStatus.Pending, profile.VerificationStatus);
            Assert.Equal(initialNic, profile.NicNumber);
        }
    }

    [Fact]
    public async Task One_teacher_cannot_update_another_teachers_profile()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var clientA = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var clientB = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string emailA = "teacher-a@example.test";
        const string emailB = "teacher-b@example.test";

        var tokenA = await RegisterVerifyLoginTeacher(clientA, host, emailA, headline: "Teacher A Initial");
        var tokenB = await RegisterVerifyLoginTeacher(clientB, host, emailB, nic: "911234567V", headline: "Teacher B Initial");

        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);

        // Teacher A updates their own profile
        var patchA = await clientA.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"headline\":\"Teacher A Modified\"}"));
        Assert.Equal(HttpStatusCode.OK, patchA.StatusCode);

        // Teacher B's profile must be untouched
        var meB = await clientB.GetAsync("/api/v1/users/me");
        var userB = await meB.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(userB?.TeacherProfile);
        Assert.Equal("Teacher B Initial", userB.TeacherProfile.Headline);
    }

    [Fact]
    public async Task Missing_profile_returns_404_without_creating_record()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-missing-profile@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email);

        // Delete the TeacherProfile record from database
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.FirstOrDefaultAsync(p => p.Headline == "Initial Headline");
            if (profile is not null)
            {
                db.TeacherProfiles.Remove(profile);
                await db.SaveChangesAsync();
            }
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"headline\":\"New Headline\"}"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        // Verify record was not recreated
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var user = await db.Users.FirstAsync(u => u.Email == email);
            var exists = await db.TeacherProfiles.AnyAsync(p => p.UserId == user.Id);
            Assert.False(exists);
        }
    }

    [Fact]
    public async Task Mixed_valid_and_invalid_request_saves_no_changes()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-atomic@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email, headline: "Initial Headline");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Valid headline, but invalid oversized bio
        var invalidPayload = new
        {
            headline = "New Headline That Should Not Save",
            bio = new string('x', 2005)
        };
        var response = await client.PatchAsync("/api/v1/teachers/me/profile", CreateJsonContent(invalidPayload));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // Verify headline was NOT updated
        var meResponse = await client.GetAsync("/api/v1/users/me");
        var meDto = await meResponse.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(meDto?.TeacherProfile);
        Assert.Equal("Initial Headline", meDto.TeacherProfile.Headline);
    }

    [Fact]
    public async Task Pending_teachers_can_edit_permitted_profile_fields()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-pending@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Verify teacher is indeed pending
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.FirstAsync(p => p.Headline == "Initial Headline");
            Assert.Equal(VerificationStatus.Pending, profile.VerificationStatus);
        }

        // Pending teacher can update headline and bio
        var patchResponse = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"headline\":\"Pending Teacher Updated\",\"bio\":\"Bio of pending teacher\"}"));
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);

        var result = await patchResponse.Content.ReadFromJsonAsync<TeacherProfileResponse>();
        Assert.NotNull(result);
        Assert.Equal("Pending Teacher Updated", result.Headline);
        Assert.Equal("Bio of pending teacher", result.Bio);
    }

    [Fact]
    public async Task Approved_teacher_verification_status_and_metadata_remain_unchanged_after_profile_edits()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-approved@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var adminId = Guid.NewGuid();
        var verifiedDate = DateTimeOffset.UtcNow.AddDays(-5);

        // Manually approve teacher in database
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.FirstAsync(p => p.Headline == "Initial Headline");
            profile.VerificationStatus = VerificationStatus.Approved;
            profile.VerifiedAtUtc = verifiedDate;
            profile.VerifiedByAdminId = adminId;
            await db.SaveChangesAsync();
        }

        // Teacher updates bio and headline
        var patchResponse = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"headline\":\"Approved Teacher New Headline\",\"bio\":\"Updated Bio\"}"));
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);

        // Verify verification status and metadata remain exactly as approved
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.FirstAsync(p => p.Headline == "Approved Teacher New Headline");
            Assert.Equal(VerificationStatus.Approved, profile.VerificationStatus);
            Assert.Equal(verifiedDate, profile.VerifiedAtUtc);
            Assert.Equal(adminId, profile.VerifiedByAdminId);
            Assert.Equal("Approved Teacher New Headline", profile.Headline);
            Assert.Equal("Updated Bio", profile.Bio);
        }
    }

    [Fact]
    public async Task Get_users_me_reflects_the_update()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-reflect@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var patchResponse = await client.PatchAsync("/api/v1/teachers/me/profile",
            CreateRawJsonContent("{\"headline\":\"Chemistry Specialist\",\"bio\":\"PhD in Organic Chemistry\"}"));
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);

        var meResponse = await client.GetAsync("/api/v1/users/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        var meDto = await meResponse.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(meDto?.TeacherProfile);
        Assert.Equal("Chemistry Specialist", meDto.TeacherProfile.Headline);
        Assert.Equal("PhD in Organic Chemistry", meDto.TeacherProfile.Bio);
    }

    [Fact]
    public async Task Revoked_sessions_remain_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-revoke@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Pre-logout patch works
        var okPatch = await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"headline\":\"Pre Logout\"}"));
        Assert.Equal(HttpStatusCode.OK, okPatch.StatusCode);

        // Logout revokes the session
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);

        // Post-logout patch is rejected
        var revokedPatch = await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"headline\":\"Post Logout\"}"));
        Assert.Equal(HttpStatusCode.Unauthorized, revokedPatch.StatusCode);
    }

    [Fact]
    public async Task Response_caching_is_disabled()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-nocache@example.test";
        var token = await RegisterVerifyLoginTeacher(client, host, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PatchAsync("/api/v1/teachers/me/profile", CreateRawJsonContent("{\"headline\":\"Cache Test\"}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Contains("no-cache", response.Headers.Pragma.ToString());
    }

    [Fact]
    public async Task OpenApi_declares_bearer_security_and_expected_response_codes()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(json);
        Assert.NotNull(doc);

        var operation = doc["paths"]?["/api/v1/teachers/me/profile"]?["patch"];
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
}
