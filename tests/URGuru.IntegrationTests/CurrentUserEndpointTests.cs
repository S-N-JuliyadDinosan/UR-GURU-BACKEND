using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Api.Users;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class CurrentUserEndpointTests
{
    private static readonly Guid TestStreamId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public async Task Anonymous_request_returns_401()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var response = await client.GetAsync("/api/v1/users/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Verified_student_receives_only_their_account_and_student_profile()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "student-me@example.test";
        const string password = "Valid!Pass123";
        const string fullName = "Student Me";
        const string school = "Jaffna Hindu College";
        const string district = "Jaffna";

        var register = new RegisterStudentRequest(email, password, fullName, 12, "Tamil", TestStreamId, school, district);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/student", register)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        var token = await AuthFlowTests.Login(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var response = await client.GetAsync("/api/v1/users/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);

        var dto = await response.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(dto);
        Assert.NotEqual(Guid.Empty, dto.UserId);
        Assert.Equal(email, dto.Email);
        Assert.Equal(fullName, dto.FullName);
        Assert.Contains(UserRoles.Student, dto.Roles);
        Assert.True(dto.EmailConfirmed);
        Assert.True(dto.IsActive);
        Assert.NotNull(dto.StudentProfile);
        Assert.Equal(12, dto.StudentProfile.Grade);
        Assert.Equal("Tamil", dto.StudentProfile.Medium);
        Assert.Equal(TestStreamId, dto.StudentProfile.StreamId);
        Assert.Equal(school, dto.StudentProfile.School);
        Assert.Equal(district, dto.StudentProfile.District);
        Assert.Null(dto.TeacherProfile);
    }

    [Fact]
    public async Task Verified_teacher_receives_their_account_verification_status_and_allowed_teacher_profile_fields()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-me@example.test";
        const string password = "Valid!Pass123";
        const string fullName = "Teacher Me";
        const string nic = "199012345678";
        const string headline = "Physics Master Teacher";

        var register = new RegisterTeacherRequest(email, password, fullName, nic, headline);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher", register)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        var token = await AuthFlowTests.Login(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var response = await client.GetAsync("/api/v1/users/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var dto = await response.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(dto);
        Assert.NotEqual(Guid.Empty, dto.UserId);
        Assert.Equal(email, dto.Email);
        Assert.Equal(fullName, dto.FullName);
        Assert.Contains(UserRoles.Teacher, dto.Roles);
        Assert.True(dto.EmailConfirmed);
        Assert.True(dto.IsActive);
        Assert.Null(dto.StudentProfile);
        Assert.NotNull(dto.TeacherProfile);
        Assert.Equal(headline, dto.TeacherProfile.Headline);
        Assert.Equal("Pending", dto.TeacherProfile.VerificationStatus);
    }

    [Fact]
    public async Task Admin_receives_their_account_without_requiring_a_student_or_teacher_profile()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "admin-user@example.test";
        const string password = "Admin!Pass123";
        const string fullName = "System Administrator";

        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var adminUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                FullName = fullName,
                EmailConfirmed = true,
                IsActive = true
            };
            var createResult = await userManager.CreateAsync(adminUser, password);
            Assert.True(createResult.Succeeded);
            var roleResult = await userManager.AddToRoleAsync(adminUser, UserRoles.Admin);
            Assert.True(roleResult.Succeeded);
        }

        var token = await AuthFlowTests.Login(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var response = await client.GetAsync("/api/v1/users/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var dto = await response.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(dto);
        Assert.Equal(email, dto.Email);
        Assert.Equal(fullName, dto.FullName);
        Assert.Contains(UserRoles.Admin, dto.Roles);
        Assert.True(dto.EmailConfirmed);
        Assert.True(dto.IsActive);
        Assert.Null(dto.StudentProfile);
        Assert.Null(dto.TeacherProfile);
    }

    [Fact]
    public async Task Two_users_cannot_read_each_others_data()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var clientA = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var clientB = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string emailA = "user-a@example.test";
        const string emailB = "user-b@example.test";
        const string password = "Valid!Pass123";

        await AuthFlowTests.RegisterAndVerify(clientA, host, emailA);
        await AuthFlowTests.RegisterAndVerify(clientB, host, emailB);

        var tokenA = await AuthFlowTests.Login(clientA, emailA, password);
        var tokenB = await AuthFlowTests.Login(clientB, emailB, password);

        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA.AccessToken);
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB.AccessToken);

        var responseA = await clientA.GetAsync("/api/v1/users/me");
        var responseB = await clientB.GetAsync("/api/v1/users/me");

        var userA = await responseA.Content.ReadFromJsonAsync<CurrentUserResponse>();
        var userB = await responseB.Content.ReadFromJsonAsync<CurrentUserResponse>();

        Assert.NotNull(userA);
        Assert.NotNull(userB);
        Assert.NotEqual(userA.UserId, userB.UserId);
        Assert.Equal(emailA, userA.Email);
        Assert.Equal(emailB, userB.Email);

        // Attempting to inject a query parameter does not return user B's account to user A
        var hijacked = await clientA.GetAsync($"/api/v1/users/me?userId={userB.UserId}");
        var hijackedUser = await hijacked.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(hijackedUser);
        Assert.Equal(userA.UserId, hijackedUser.UserId);
        Assert.Equal(emailA, hijackedUser.Email);
    }

    [Fact]
    public async Task Sensitive_fields_are_absent_from_the_JSON_response()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "teacher-sensitive@example.test";
        const string password = "Valid!Pass123";
        const string nic = "901234567V";

        var register = new RegisterTeacherRequest(email, password, "Sensitive Teacher", nic, "Mathematics");
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher", register)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        var token = await AuthFlowTests.Login(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var response = await client.GetAsync("/api/v1/users/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();

        // Sensitive identity, credential and session fields must never appear
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("concurrencyStamp", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("refreshToken", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("suspensionReason", rawJson, StringComparison.OrdinalIgnoreCase);

        // Sensitive teacher fields (NIC, documents, admin reviews) must never appear
        Assert.DoesNotContain("nicNumber", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(nic, rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("identityDocuments", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secureStorageKey", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("verificationReviews", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("verifiedByAdminId", rawJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Missing_profile_data_does_not_cause_HTTP_500()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "orphan-student@example.test";
        const string password = "Valid!Pass123";

        await AuthFlowTests.RegisterAndVerify(client, host, email);

        // Manually delete the student's profile to test resilience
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

        var token = await AuthFlowTests.Login(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var response = await client.GetAsync("/api/v1/users/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var dto = await response.Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.NotNull(dto);
        Assert.Contains(UserRoles.Student, dto.Roles);
        Assert.Null(dto.StudentProfile);
        Assert.Null(dto.TeacherProfile);
    }

    [Fact]
    public async Task Existing_authentication_restrictions_still_reject_invalid_or_revoked_sessions()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        const string email = "logout-check@example.test";
        const string password = "Valid!Pass123";

        await AuthFlowTests.RegisterAndVerify(client, host, email);
        var token = await AuthFlowTests.Login(client, email, password);

        // Tampered token returns 401
        var parts = token.AccessToken.Split('.');
        parts[2] = (parts[2][0] == 'A' ? "B" : "A") + parts[2][1..];
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", string.Join('.', parts));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/users/me")).StatusCode);

        // Valid token returns 200
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/users/me")).StatusCode);

        // After logout, session is revoked, returning 401
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/users/me")).StatusCode);

        // Deactivated / suspended user cannot access account
        var token2 = await AuthFlowTests.Login(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/users/me")).StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var user = await db.Users.FirstAsync(u => u.Email == email);
            user.IsActive = false;
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/users/me")).StatusCode);
    }

    [Fact]
    public async Task OpenApi_declares_bearer_authentication_for_users_me()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(json);
        Assert.NotNull(doc);

        var operation = doc["paths"]?["/api/v1/users/me"]?["get"];
        Assert.NotNull(operation);

        var security = operation["security"]?.AsArray();
        Assert.NotNull(security);
        Assert.NotEmpty(security);
        Assert.NotNull(security[0]?["Bearer"]);

        var responses = operation["responses"];
        Assert.NotNull(responses);
        Assert.NotNull(responses["200"]);
        Assert.NotNull(responses["401"]);
    }
}
