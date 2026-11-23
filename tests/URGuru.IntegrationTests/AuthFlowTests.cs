using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using URGuru.BuildingBlocks.Security;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class AuthFlowTests
{
    [Fact]
    public async Task Student_can_register_verify_login_refresh_and_logout()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var streamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        var register = new RegisterStudentRequest("student@example.test", "Valid!Pass123", "Student One",
            12, "Tamil", streamId, null, null);
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/register/student", register)).StatusCode);
        Assert.NotNull(host.Email.VerificationToken);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
                new VerifyEmailRequest(register.Email, host.Email.VerificationToken!))).StatusCode);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(register.Email, register.Password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var first = await login.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(first);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);

        var refreshed = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(first.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var second = await refreshed.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(second);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Replay_revokes_replacement_session()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await RegisterAndVerify(client, host, "replay@example.test");
        var first = await Login(client, "replay@example.test", "Valid!Pass123");
        var rotated = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(first.RefreshToken));
        var second = await rotated.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(second);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(first.RefreshToken))).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Duplicate_registration_and_recovery_do_not_reveal_account()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await RegisterAndVerify(client, host, "known@example.test");
        var streamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/register/student",
                new RegisterStudentRequest("known@example.test", "Valid!Pass123", "Duplicate", 12, "Tamil", streamId, null, null))).StatusCode);
        var weakKnown = await client.PostAsJsonAsync("/api/v1/auth/register/student",
            new RegisterStudentRequest("known@example.test", "weak", "Duplicate", 12, "Tamil", streamId, null, null));
        var weakUnknown = await client.PostAsJsonAsync("/api/v1/auth/register/student",
            new RegisterStudentRequest("unknown@example.test", "weak", "Unknown", 12, "Tamil", streamId, null, null));
        Assert.Equal(weakKnown.StatusCode, weakUnknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, weakKnown.StatusCode);
        var known = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new EmailRequest("known@example.test"));
        var unknown = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new EmailRequest("unknown@example.test"));
        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
    }

    [Fact]
    public async Task Invalid_password_and_grade_are_rejected()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await RegisterAndVerify(client, host, "invalid@example.test");
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("invalid@example.test", "wrong"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/auth/register/student",
                new RegisterStudentRequest("other@example.test", "Valid!Pass123", "Other", 11, "Tamil",
                    Guid.Parse("44444444-4444-4444-4444-444444444444"), null, null))).StatusCode);
    }

    [Fact]
    public async Task Lockout_and_suspension_block_login_and_existing_token()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await RegisterAndVerify(client, host, "locked@example.test");
        for (var attempt = 0; attempt < 5; attempt++)
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("locked@example.test", "wrong"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("locked@example.test", "Valid!Pass123"))).StatusCode);

        await RegisterAndVerify(client, host, "suspended@example.test");
        var token = await Login(client, "suspended@example.test", "Valid!Pass123");
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == "suspended@example.test");
            user.IsActive = false;
            await db.SaveChangesAsync();
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(token.RefreshToken))).StatusCode);
    }

    [Fact]
    public async Task Expired_refresh_token_is_rejected()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await RegisterAndVerify(client, host, "expired@example.test");
        var token = await Login(client, "expired@example.test", "Valid!Pass123");
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var session = await db.UserSessions.SingleAsync();
            session.ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(token.RefreshToken))).StatusCode);
    }

    [Fact]
    public async Task Teacher_starts_pending_and_student_cannot_satisfy_teacher_policy()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
                new RegisterTeacherRequest("teacher@example.test", "Valid!Pass123", "Teacher One", "199012345678", null))).StatusCode);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            Assert.Equal(VerificationStatus.Pending, (await db.TeacherProfiles.SingleAsync()).VerificationStatus);
            Assert.Empty(db.StudentProfiles);
        }
        await RegisterAndVerify(client, host, "studentrole@example.test");
        var student = await Login(client, "studentrole@example.test", "Valid!Pass123");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("sub", "student"), new Claim("role", UserRoles.Student),
            new Claim(AuthTokenIssuer.TeacherVerifiedClaim, "false")
        }, "test", "sub", "role"));
        var auth = host.Services.GetRequiredService<IAuthorizationService>();
        Assert.False((await auth.AuthorizeAsync(principal, AuthorizationPolicies.ApprovedTeacher)).Succeeded);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Email_unavailable_fails_closed_without_creating_user()
    {
        using var host = new AuthHost();
        host.Email.IsAvailable = false;
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.ServiceUnavailable,
            (await client.PostAsJsonAsync("/api/v1/auth/register/student",
                new RegisterStudentRequest("blocked@example.test", "Valid!Pass123", "Blocked", 12, "Tamil",
                    Guid.Parse("44444444-4444-4444-4444-444444444444"), null, null))).StatusCode);
        using var scope = host.Services.CreateScope();
        Assert.Empty(scope.ServiceProvider.GetRequiredService<URGuruDbContext>().Users);
    }

    [Fact]
    public async Task Role_removal_and_security_stamp_change_invalidate_existing_token()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await RegisterAndVerify(client, host, "rolechange@example.test");
        var old = await Login(client, "rolechange@example.test", "Valid!Pass123");
        using (var scope = host.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await manager.FindByEmailAsync("rolechange@example.test"))!;
            Assert.True((await manager.RemoveFromRoleAsync(user, UserRoles.Student)).Succeeded);
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", old.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);

        var replacement = await Login(client, "rolechange@example.test", "Valid!Pass123");
        using (var scope = host.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await manager.FindByEmailAsync("rolechange@example.test"))!;
            Assert.True((await manager.UpdateSecurityStampAsync(user)).Succeeded);
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", replacement.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Password_reset_revokes_prior_session()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await RegisterAndVerify(client, host, "reset@example.test");
        var prior = await Login(client, "reset@example.test", "Valid!Pass123");
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new EmailRequest("reset@example.test"))).StatusCode);
        Assert.NotNull(host.Email.ResetToken);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/reset-password",
                new ResetRequest("reset@example.test", host.Email.ResetToken!, "New!Pass123"))).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", prior.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("reset@example.test", "Valid!Pass123"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("reset@example.test", "New!Pass123"))).StatusCode);
    }

    private static async Task RegisterAndVerify(HttpClient client, AuthHost host, string address)
    {
        var streamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/register/student",
                new RegisterStudentRequest(address, "Valid!Pass123", "Test Student", 12, "Tamil", streamId, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
                new VerifyEmailRequest(address, host.Email.VerificationToken!))).StatusCode);
    }

    private static async Task<TokenResponse> Login(HttpClient client, string address, string password)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(address, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    private sealed class AuthHost : WebApplicationFactory<Program>
    {
        public TestEmailSender Email { get; } = new();
        private readonly string _databaseName = Guid.NewGuid().ToString();

        public new HttpClient CreateClient(WebApplicationFactoryClientOptions options)
        {
            var client = base.CreateClient(options);
            using var scope = Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<URGuruDbContext>().Database.EnsureCreated();
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<URGuruDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<URGuruDbContext>>();
                services.AddDbContext<URGuruDbContext>(options =>
                    options.UseInMemoryDatabase(_databaseName));
                services.RemoveAll<IEmailNotificationSender>();
                services.AddSingleton<IEmailNotificationSender>(Email);
            });
        }
    }

    private sealed class TestEmailSender : IEmailNotificationSender
    {
        public bool IsAvailable { get; set; } = true;
        public string? VerificationToken { get; private set; }
        public string? ResetToken { get; private set; }
        public Task SendVerificationAsync(string email, string token, CancellationToken cancellationToken)
        {
            VerificationToken = token;
            return Task.CompletedTask;
        }
        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken)
        {
            ResetToken = token;
            return Task.CompletedTask;
        }
    }
}
