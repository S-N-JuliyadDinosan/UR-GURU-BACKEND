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

    [Fact]
    public async Task Delivery_failure_allows_resend_then_login()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        host.Email.FailDelivery = true;
        var request = new RegisterStudentRequest("retry@example.test", "Valid!Pass123", "Retry Student",
            12, "Tamil", Guid.Parse("44444444-4444-4444-4444-444444444444"), null, null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable,
            (await client.PostAsJsonAsync("/api/v1/auth/register/student", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(request.Email, request.Password))).StatusCode);
        host.Email.FailDelivery = false;
        host.Clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/resend-verification", new EmailRequest(request.Email))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact", new VerifyEmailRequest(request.Email, host.Email.VerificationToken!))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(request.Email, request.Password))).StatusCode);
    }

    [Fact]
    public async Task Security_stamp_change_also_blocks_refresh()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await RegisterAndVerify(client, host, "stamp@example.test");
        var token = await Login(client, "stamp@example.test", "Valid!Pass123");
        using (var scope = host.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await manager.FindByEmailAsync("stamp@example.test"))!;
            Assert.True((await manager.UpdateSecurityStampAsync(user)).Succeeded);
        }
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(token.RefreshToken))).StatusCode);
    }

    [Fact]
    public async Task Password_change_and_logout_all_revoke_every_session()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await RegisterAndVerify(client, host, "change@example.test");
        var first = await Login(client, "change@example.test", "Valid!Pass123");
        var second = await Login(client, "change@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest("wrong", "Changed!Pass123"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/change-password",
            new ChangePasswordRequest("Valid!Pass123", "Changed!Pass123"))).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(first.RefreshToken))).StatusCode);
        var fresh = await Login(client, "change@example.test", "Changed!Pass123");
        var other = await Login(client, "change@example.test", "Changed!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fresh.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout-all", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", other.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Verification_cannot_be_replayed_and_tokens_are_not_cached()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await RegisterAndVerify(client, host, "verifyonce@example.test");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest("verifyonce@example.test", host.Email.VerificationToken!))).StatusCode);
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("verifyonce@example.test", "Valid!Pass123"));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Anonymous_and_tampered_tokens_cannot_access_account()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/v1/auth/logout-all", null)).StatusCode);
        await RegisterAndVerify(client, host, "tampered@example.test");
        var token = await Login(client, "tampered@example.test", "Valid!Pass123");
        var parts = token.AccessToken.Split('.');
        parts[2] = (parts[2][0] == 'A' ? "B" : "A") + parts[2][1..];
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", string.Join('.', parts));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Unconfirmed_login_invalid_nic_and_reused_reset_are_rejected()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var invalidNic = await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
            new RegisterTeacherRequest("teacher@example.test", "Valid!Pass123", "Teacher", "not-a-nic", null));
        Assert.Equal(HttpStatusCode.Accepted, invalidNic.StatusCode);
        Assert.Equal("Invalid NIC number", (await invalidNic.Content.ReadFromJsonAsync<TeacherRegistrationResponse>())!.Warning);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher",
            new RegisterTeacherRequest("teacher@example.test", "Valid!Pass123", "Teacher", "901234567V", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("teacher@example.test", "Valid!Pass123"))).StatusCode);
        await RegisterAndVerify(client, host, "resetonce@example.test");
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new EmailRequest("resetonce@example.test"))).StatusCode);
        var request = new ResetRequest("resetonce@example.test", host.Email.ResetToken!, "Changed!Pass123");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/reset-password", request)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/reset-password", request)).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Mailbox_storage_failure_returns_503_and_can_be_retried(bool denied)
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var password = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)) + "!aA";
        var request = new RegisterStudentRequest("mailbox-retry@example.test", password, "Mailbox Retry", 12,
            "Tamil", Guid.Parse("44444444-4444-4444-4444-444444444444"), null, null);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/student", request)).StatusCode);
        host.Email.Failure = denied ? new UnauthorizedAccessException("test storage denied") : new IOException("test storage unavailable");
        host.Clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync("/api/v1/auth/resend-verification",
            new EmailRequest(request.Email))).StatusCode);
        host.Email.Failure = null;
        host.Clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/resend-verification",
            new EmailRequest(request.Email))).StatusCode);
    }

    [Fact]
    public async Task Verification_with_raw_newlines_in_json_returns_400()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var content = new StringContent("{\"email\":\"test@example.test\",\"token\":\"encoded\nbody\"}",
            System.Text.Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsync("/api/v1/auth/verify-contact", content)).StatusCode);
    }

    [Fact]
    public async Task Otp_is_six_digits_expires_after_10_minutes_and_is_single_use()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var streamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        var email = "otp-expiry@example.test";

        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/register/student",
                new RegisterStudentRequest(email, "Valid!Pass123", "Student OTP", 12, "Tamil", streamId, null, null))).StatusCode);

        var firstCode = host.Email.VerificationToken;
        Assert.NotNull(firstCode);
        Assert.Matches(@"^\d{6}$", firstCode);

        // Login blocked before verification
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "Valid!Pass123"))).StatusCode);

        // Advance past 10-minute expiry
        host.Clock.Advance(TimeSpan.FromMinutes(10).Add(TimeSpan.FromSeconds(1)));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact", new VerifyEmailRequest(email, firstCode))).StatusCode);

        // Resend issues a new code and invalidates old
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/resend-verification", new EmailRequest(email))).StatusCode);
        var secondCode = host.Email.VerificationToken;
        Assert.NotNull(secondCode);
        Assert.Matches(@"^\d{6}$", secondCode);

        // Verify succeeds once
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact", new VerifyEmailRequest(email, secondCode))).StatusCode);

        // Single-use: second attempt with same code fails
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact", new VerifyEmailRequest(email, secondCode))).StatusCode);

        // Login succeeds after verification
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "Valid!Pass123"))).StatusCode);
    }

    [Fact]
    public async Task Otp_invalidates_after_five_failed_attempts_and_enforces_resend_limits()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var streamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        var email = "otp-attempts@example.test";

        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/register/student",
                new RegisterStudentRequest(email, "Valid!Pass123", "Student Attempts", 12, "Tamil", streamId, null, null))).StatusCode);
        var validCode = host.Email.VerificationToken!;
        var wrongCode = validCode == "000000" ? "000001" : "000000";

        // 5 failed attempts
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await client.PostAsJsonAsync("/api/v1/auth/verify-contact", new VerifyEmailRequest(email, wrongCode))).StatusCode);
        }

        // Even the valid code is now rejected
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact", new VerifyEmailRequest(email, validCode))).StatusCode);

        // Cooldown: immediate resend returns 202 but does NOT send a new code
        var previousToken = host.Email.VerificationToken;
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/resend-verification", new EmailRequest(email))).StatusCode);
        Assert.Equal(previousToken, host.Email.VerificationToken);

        // Advance past 60s cooldown -> resend succeeds
        host.Clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/resend-verification", new EmailRequest(email))).StatusCode);
        var newCode = host.Email.VerificationToken!;

        // Old code still invalid, new code works
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact", new VerifyEmailRequest(email, validCode))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact", new VerifyEmailRequest(email, newCode))).StatusCode);
    }

    [Fact]
    public async Task Existing_unverified_account_without_otp_can_resend_and_verify()
    {
        using var host = new AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var email = "legacy-unverified@example.test";

        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                Email = email,
                UserName = email,
                FullName = "Legacy Unverified",
                EmailConfirmed = false
            };
            Assert.True((await userManager.CreateAsync(user, "Valid!Pass123")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(user, UserRoles.Student)).Succeeded);
        }

        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/resend-verification", new EmailRequest(email))).StatusCode);
        Assert.NotNull(host.Email.VerificationToken);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
                new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);
    }

    internal static async Task RegisterAndVerify(HttpClient client, AuthHost host, string address)
    {
        var streamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/register/student",
                new RegisterStudentRequest(address, "Valid!Pass123", "Test Student", 12, "Tamil", streamId, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
                new VerifyEmailRequest(address, host.Email.VerificationToken!))).StatusCode);
    }

    internal static async Task<TokenResponse> Login(HttpClient client, string address, string password)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(address, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    internal sealed class AuthHost(string? sqlConnection = null,
        Action<IServiceCollection>? customizeServices = null) : WebApplicationFactory<Program>
    {
        public TestEmailSender Email { get; } = new();
        public TestTimeProvider Clock { get; } = new();
        private readonly string _databaseName = Guid.NewGuid().ToString();

        public new HttpClient CreateClient(WebApplicationFactoryClientOptions options)
        {
            var client = base.CreateClient(options);
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            if (sqlConnection is null) db.Database.EnsureCreated();
            else db.Database.Migrate();
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("BatchLifecycle:SweepEnabled", "false"); // deterministic tests: no background batch sweep
            builder.UseSetting("BackgroundJobs:Enabled", "false");
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<URGuruDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<URGuruDbContext>>();
                services.AddDbContext<URGuruDbContext>(options =>
                {
                    if (sqlConnection is null) options.UseInMemoryDatabase(_databaseName);
                    else options.UseSqlServer(sqlConnection);
                });
                services.RemoveAll<IEmailNotificationSender>();
                services.AddSingleton<IEmailNotificationSender>(Email);
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(Clock);
                customizeServices?.Invoke(services);
            });
        }
    }

    internal sealed class TestTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    internal sealed class TestEmailSender : IEmailNotificationSender
    {
        public bool IsAvailable { get; set; } = true;
        public bool FailDelivery { get; set; }
        public Exception? Failure { get; set; }
        public string? VerificationToken { get; private set; }
        public string? ResetToken { get; private set; }
        public (string Email, DateTimeOffset ScheduledAtUtc, string MeetLink)? InterviewNotification { get; private set; }
        public bool FailInterviewDelivery { get; set; }
        public (string Email, string Decision, string Reason)? FinalDecisionNotification { get; private set; }
        public bool FailFinalDecisionDelivery { get; set; }
        public Task SendVerificationAsync(string email, string token, CancellationToken cancellationToken)
        {
            if (Failure is not null) throw Failure;
            if (FailDelivery) throw new System.Net.Mail.SmtpException("Test delivery failure");
            VerificationToken = token;
            return Task.CompletedTask;
        }
        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken)
        {
            ResetToken = token;
            return Task.CompletedTask;
        }
        public Task SendTeacherInterviewAsync(string email, DateTimeOffset scheduledAtUtc,
            string meetLink, CancellationToken cancellationToken)
        {
            if (FailInterviewDelivery) throw new System.Net.Mail.SmtpException("Interview delivery failed");
            InterviewNotification = (email, scheduledAtUtc, meetLink);
            return Task.CompletedTask;
        }
        public Task SendTeacherFinalDecisionAsync(string email, string decision, string reason,
            CancellationToken cancellationToken)
        {
            if (FailFinalDecisionDelivery) throw new System.Net.Mail.SmtpException("Decision delivery failed");
            FinalDecisionNotification = (email, decision, reason);
            return Task.CompletedTask;
        }
    }
}
