using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using URGuru.Api.Infrastructure.Auth;
using URGuru.Modules.Identity.Domain.Entities;
using URGuru.Modules.Identity.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Domain.Entities;
using URGuru.Modules.Profiles.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/v1/auth").WithTags("Authentication");
        auth.MapPost("/register/student", (RegisterRequest request, IdentityDbContext identity, ProfilesDbContext profiles,
            IPasswordHasher<UserAccount> hasher, CancellationToken ct) =>
            Register(request, "Student", identity, profiles, hasher, ct)).WithName("IDE-001");
        auth.MapPost("/register/teacher", (RegisterRequest request, IdentityDbContext identity, ProfilesDbContext profiles,
            IPasswordHasher<UserAccount> hasher, CancellationToken ct) =>
            Register(request, "Teacher", identity, profiles, hasher, ct)).WithName("IDE-002");
        auth.MapPost("/login", Login).WithName("IDE-003");
        auth.MapPost("/token/refresh", Refresh).WithName("IDE-004");
        auth.MapPost("/logout", Logout).RequireAuthorization().WithName("IDE-005");
        auth.MapPost("/logout-all", LogoutAll).RequireAuthorization().WithName("IDE-006");
        auth.MapGet("/sessions", GetSessions).RequireAuthorization().WithName("IDE-007");
        auth.MapDelete("/sessions/{sessionId:guid}", RevokeSession).RequireAuthorization().WithName("IDE-008");
        auth.MapPost("/email/verification/send", SendEmailVerification).WithName("IDE-009");
        auth.MapPost("/email/verification/confirm", ConfirmEmailVerification).WithName("IDE-010");
        auth.MapPost("/password/forgot", ForgotPassword).WithName("IDE-013");
        auth.MapPost("/password/reset", ResetPassword).WithName("IDE-014");
        auth.MapPatch("/password/change", ChangePassword).RequireAuthorization().WithName("IDE-015");
        auth.MapGet("/me", Me).RequireAuthorization().WithName("IDE-016");
        return app;
    }

    private static async Task<IResult> Register(RegisterRequest request, string roleCode,
        IdentityDbContext identity, ProfilesDbContext registeredProfiles,
        IPasswordHasher<UserAccount> hasher, CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email) || email.Length > 256 ||
            !MailAddress.TryCreate(email, out var address) || address.Address != email ||
            request.Password is null || request.Password.Length is < 12 or > 128 ||
            request.DisplayName is { Length: > 160 } || request.Phone is { Length: > 32 })
            return Results.BadRequest(new { error = "Invalid registration details." });
        if (await identity.UserAccount.AnyAsync(u => u.Email == email, cancellationToken))
            return Results.Conflict(new { error = "An account with this email already exists." });
        var role = await identity.Role.SingleOrDefaultAsync(r => r.Code == roleCode && r.IsActive == true, cancellationToken);
        if (role is null) return Results.Problem("Required role is not configured.", statusCode: 503);

        var now = DateTime.UtcNow;
        var user = new UserAccount { UserId = Guid.NewGuid(), Email = email,
            Phone = request.Phone?.Trim(), DisplayName = request.DisplayName?.Trim(),
            AccountStatus = "PendingVerification", CreatedAt = now };
        user.PasswordHash = hasher.HashPassword(user, request.Password);

        identity.UserAccount.Add(user);
        identity.UserRole.Add(new UserRole { UserRoleId = Guid.NewGuid(), UserId = user.UserId,
            RoleId = role.RoleId, AssignedAt = now });
        var studentProfile = roleCode == "Student" ? new StudentProfile { StudentId = Guid.NewGuid(), UserId = user.UserId,
            ProfileStatus = "Pending", RegisteredAt = now } : null;
        var teacherProfile = roleCode == "Teacher" ? new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = user.UserId,
            ApprovalStatus = "Pending", UpdatedAt = now } : null;
        try
        {
            if (identity.Database.IsRelational())
            {
                // Both modules share one SQL connection and transaction for account/profile creation.
                await identity.Database.OpenConnectionAsync(cancellationToken);
                await using var transaction = await identity.Database.BeginTransactionAsync(cancellationToken);
                var profileOptions = new DbContextOptionsBuilder<ProfilesDbContext>()
                    .UseSqlServer(identity.Database.GetDbConnection()).Options;
                await using var profiles = new ProfilesDbContext(profileOptions);
                await profiles.Database.UseTransactionAsync(transaction.GetDbTransaction(), cancellationToken);
                if (studentProfile is not null) profiles.StudentProfile.Add(studentProfile);
                if (teacherProfile is not null) profiles.TeacherProfile.Add(teacherProfile);
                await identity.SaveChangesAsync(cancellationToken);
                await profiles.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            else
            {
                // Supports non-relational test providers; production uses the transaction above.
                if (studentProfile is not null) registeredProfiles.StudentProfile.Add(studentProfile);
                if (teacherProfile is not null) registeredProfiles.TeacherProfile.Add(teacherProfile);
                await identity.SaveChangesAsync(cancellationToken);
                await registeredProfiles.SaveChangesAsync(cancellationToken);
            }
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { error = "Account registration conflicted with existing data." });
        }
        return Results.Created($"/api/v1/auth/me", new { user.UserId, verificationRequired = true });
    }

    private static async Task<IResult> Login(LoginRequest request, IdentityDbContext identity,
        IPasswordHasher<UserAccount> hasher, LocalTokenIssuer issuer, MfaService mfa,
        CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim().ToLowerInvariant();
        var user = await identity.UserAccount.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null || string.IsNullOrEmpty(user.PasswordHash) || request.Password is null ||
            hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
            return Results.Unauthorized();
        if (user.AccountStatus != "Active" || user.EmailVerifiedAt is null)
            return Results.Problem("Account verification or activation is required.", statusCode: 403);
        var mfaEnabled = await identity.MfaCredential.AnyAsync(m =>
            m.UserId == user.UserId && m.EnabledAt != null, cancellationToken);
        if (mfaEnabled && !await mfa.VerifyAsync(user.UserId, request.MfaCode, identity, cancellationToken))
            return Results.Problem("MFA code is required or invalid.", statusCode: 403);

        var sessionId = Guid.NewGuid();
        var refresh = AuthSecurity.NewRefreshToken(sessionId);
        var session = new AuthSession { SessionId = sessionId, UserId = user.UserId,
            RefreshTokenHash = AuthSecurity.Sha256(refresh), CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(30), MfaVerifiedAt = mfaEnabled ? DateTime.UtcNow : null,
            DeviceLabel = request.DeviceLabel is { Length: <= 200 }
                ? request.DeviceLabel : null };
        identity.AuthSession.Add(session);
        user.LastLoginAt = DateTime.UtcNow;
        await identity.SaveChangesAsync(cancellationToken);
        var roles = await RolesFor(user.UserId, identity, cancellationToken);
        var access = issuer.Issue(user.UserId, sessionId, roles, mfaEnabled);
        return Results.Ok(new SessionTokens(access.Value, access.ExpiresAt, refresh, sessionId));
    }

    private static async Task<IResult> Refresh(RefreshRequest request, IdentityDbContext identity,
        LocalTokenIssuer issuer, CancellationToken cancellationToken)
    {
        var parts = request.RefreshToken?.Split('.', 2);
        if (parts is not { Length: 2 } || !Guid.TryParseExact(parts[0], "N", out var sessionId))
            return Results.Unauthorized();
        var session = await identity.AuthSession.SingleOrDefaultAsync(s => s.SessionId == sessionId, cancellationToken);
        if (session is null || session.RevokedAt is not null || session.ExpiresAt <= DateTime.UtcNow)
            return Results.Unauthorized();
        if (!AuthSecurity.MatchesHash(request.RefreshToken!, session.RefreshTokenHash))
        {
            session.RevokedAt = DateTime.UtcNow;
            await identity.SaveChangesAsync(cancellationToken);
            return Results.Unauthorized();
        }
        var user = await identity.UserAccount.SingleOrDefaultAsync(u => u.UserId == session.UserId, cancellationToken);
        if (user?.AccountStatus != "Active") return Results.Unauthorized();
        var mfaEnabled = await identity.MfaCredential.AnyAsync(m => m.UserId == user.UserId && m.EnabledAt != null, cancellationToken);
        if (mfaEnabled && session.MfaVerifiedAt is null) return Results.Unauthorized();
        var refresh = AuthSecurity.NewRefreshToken(sessionId);
        session.RefreshTokenHash = AuthSecurity.Sha256(refresh);
        session.LastUsedAt = DateTime.UtcNow;
        await identity.SaveChangesAsync(cancellationToken);
        var roles = await RolesFor(user.UserId, identity, cancellationToken);
        var access = issuer.Issue(user.UserId, sessionId, roles, mfaEnabled);
        return Results.Ok(new SessionTokens(access.Value, access.ExpiresAt, refresh, sessionId));
    }

    private static async Task<IResult> Logout(ClaimsPrincipal principal, IdentityDbContext identity,
        CancellationToken cancellationToken)
    {
        var userId = UserId(principal);
        if (!Guid.TryParse(principal.FindFirstValue("sid"), out var sessionId) || userId is null)
            return Results.Unauthorized();
        var session = await identity.AuthSession.SingleOrDefaultAsync(s =>
            s.SessionId == sessionId && s.UserId == userId, cancellationToken);
        if (session is null) return Results.NotFound();
        session.RevokedAt ??= DateTime.UtcNow;
        await identity.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> LogoutAll(ClaimsPrincipal principal, IdentityDbContext identity,
        CancellationToken cancellationToken)
    {
        var userId = UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var sessions = await identity.AuthSession.Where(s => s.UserId == userId && s.RevokedAt == null)
            .ToArrayAsync(cancellationToken);
        foreach (var session in sessions) session.RevokedAt = DateTime.UtcNow;
        await identity.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetSessions(ClaimsPrincipal principal, IdentityDbContext identity,
        CancellationToken cancellationToken)
    {
        var userId = UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var sessions = await identity.AuthSession.AsNoTracking().Where(s => s.UserId == userId && s.RevokedAt == null)
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new { s.SessionId, s.DeviceLabel, s.CreatedAt, s.LastUsedAt, s.ExpiresAt })
            .ToArrayAsync(cancellationToken);
        return Results.Ok(sessions);
    }

    private static async Task<IResult> RevokeSession(Guid sessionId, ClaimsPrincipal principal,
        IdentityDbContext identity, CancellationToken cancellationToken)
    {
        var userId = UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var session = await identity.AuthSession.SingleOrDefaultAsync(s =>
            s.SessionId == sessionId && s.UserId == userId, cancellationToken);
        if (session is null) return Results.NotFound();
        session.RevokedAt ??= DateTime.UtcNow;
        await identity.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> SendEmailVerification(EmailRequest request, IdentityDbContext identity,
        IEmailDelivery delivery, ChallengeHasher hasher, IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(configuration["Email:Smtp:Host"]) ||
            string.IsNullOrWhiteSpace(configuration["Email:Smtp:From"]))
            return Results.Problem("SMTP delivery is not configured.", statusCode: 503);
        var email = request.Email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email)) return Results.BadRequest();
        var user = await identity.UserAccount.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null || user.EmailVerifiedAt is not null) return Results.Accepted();
        var recent = await identity.AuthChallenge.AsNoTracking()
            .Where(c => c.UserId == user.UserId && c.Purpose == "EmailVerification")
            .OrderByDescending(c => c.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (recent is not null && recent.CreatedAt > DateTime.UtcNow.AddMinutes(-1))
            return Results.Accepted();
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        var challenge = new AuthChallenge { ChallengeId = Guid.NewGuid(), UserId = user.UserId,
            Purpose = "EmailVerification", CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddMinutes(10) };
        challenge.CodeHash = hasher.Hash(challenge.ChallengeId, code);
        try
        {
            await delivery.SendAsync(email, "UR GURU email verification",
                $"Your UR GURU verification code is {code}. It expires in 10 minutes.", cancellationToken);
        }
        catch (SmtpException)
        {
            return Results.Problem("Email delivery is temporarily unavailable.", statusCode: 503);
        }
        identity.AuthChallenge.Add(challenge);
        await identity.SaveChangesAsync(cancellationToken);
        return Results.Accepted();
    }

    private static async Task<IResult> ConfirmEmailVerification(ConfirmEmailRequest request,
        IdentityDbContext identity, ChallengeHasher hasher, CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim().ToLowerInvariant();
        var user = await identity.UserAccount.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null) return Results.BadRequest(new { error = "Invalid or expired code." });
        var challenge = await identity.AuthChallenge
            .Where(c => c.UserId == user.UserId && c.Purpose == "EmailVerification")
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (challenge is null || challenge.ConsumedAt is not null || challenge.ExpiresAt <= DateTime.UtcNow ||
            challenge.AttemptCount >= 5)
            return Results.BadRequest(new { error = "Invalid or expired code." });
        challenge.AttemptCount++;
        if (!hasher.Verify(challenge.ChallengeId, request.Code ?? "", challenge.CodeHash))
        {
            await identity.SaveChangesAsync(cancellationToken);
            return Results.BadRequest(new { error = "Invalid or expired code." });
        }
        challenge.ConsumedAt = DateTime.UtcNow;
        user.EmailVerifiedAt = DateTime.UtcNow;
        if (user.AccountStatus == "PendingVerification") user.AccountStatus = "Active";
        await identity.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ChangePassword(ChangePasswordRequest request, ClaimsPrincipal principal,
        IdentityDbContext identity, IPasswordHasher<UserAccount> hasher, CancellationToken cancellationToken)
    {
        var userId = UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var user = await identity.UserAccount.SingleOrDefaultAsync(u => u.UserId == userId, cancellationToken);
        if (user is null || string.IsNullOrEmpty(user.PasswordHash) || request.CurrentPassword is null ||
            hasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
            return Results.BadRequest(new { error = "Invalid current password." });
        if (request.NewPassword is null || request.NewPassword.Length is < 12 or > 128)
            return Results.BadRequest(new { error = "New password must contain 12 to 128 characters." });
        user.PasswordHash = hasher.HashPassword(user, request.NewPassword);
        var sessions = await identity.AuthSession.Where(s => s.UserId == userId && s.RevokedAt == null)
            .ToArrayAsync(cancellationToken);
        foreach (var session in sessions) session.RevokedAt = DateTime.UtcNow;
        await identity.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ForgotPassword(EmailRequest request, IdentityDbContext identity,
        IEmailDelivery delivery, ChallengeHasher hasher, IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(configuration["Email:Smtp:Host"]) ||
            string.IsNullOrWhiteSpace(configuration["Email:Smtp:From"]))
            return Results.Problem("SMTP delivery is not configured.", statusCode: 503);
        var email = request.Email?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email)) return Results.BadRequest();
        var user = await identity.UserAccount.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null || user.AccountStatus != "Active") return Results.Accepted();
        var recent = await identity.AuthChallenge.AsNoTracking()
            .Where(c => c.UserId == user.UserId && c.Purpose == "PasswordReset")
            .OrderByDescending(c => c.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (recent is not null && recent.CreatedAt > DateTime.UtcNow.AddMinutes(-1))
            return Results.Accepted();
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        var challenge = new AuthChallenge { ChallengeId = Guid.NewGuid(), UserId = user.UserId,
            Purpose = "PasswordReset", CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddMinutes(10) };
        challenge.CodeHash = hasher.Hash(challenge.ChallengeId, code);
        try
        {
            await delivery.SendAsync(email, "UR GURU password reset",
                $"Your UR GURU password reset code is {code}. It expires in 10 minutes.", cancellationToken);
        }
        catch (SmtpException)
        {
            return Results.Problem("Email delivery is temporarily unavailable.", statusCode: 503);
        }
        identity.AuthChallenge.Add(challenge);
        await identity.SaveChangesAsync(cancellationToken);
        return Results.Accepted();
    }

    private static async Task<IResult> ResetPassword(ResetPasswordRequest request, IdentityDbContext identity,
        ChallengeHasher hasher, IPasswordHasher<UserAccount> passwordHasher,
        CancellationToken cancellationToken)
    {
        if (request.NewPassword is null || request.NewPassword.Length is < 12 or > 128)
            return Results.BadRequest(new { error = "New password must contain 12 to 128 characters." });
        var email = request.Email?.Trim().ToLowerInvariant();
        var user = await identity.UserAccount.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null) return Results.BadRequest(new { error = "Invalid or expired code." });
        var challenge = await identity.AuthChallenge
            .Where(c => c.UserId == user.UserId && c.Purpose == "PasswordReset")
            .OrderByDescending(c => c.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (challenge is null || challenge.ConsumedAt is not null || challenge.ExpiresAt <= DateTime.UtcNow ||
            challenge.AttemptCount >= 5)
            return Results.BadRequest(new { error = "Invalid or expired code." });
        challenge.AttemptCount++;
        if (!hasher.Verify(challenge.ChallengeId, request.Code ?? "", challenge.CodeHash))
        {
            await identity.SaveChangesAsync(cancellationToken);
            return Results.BadRequest(new { error = "Invalid or expired code." });
        }
        challenge.ConsumedAt = DateTime.UtcNow;
        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        var sessions = await identity.AuthSession.Where(s => s.UserId == user.UserId && s.RevokedAt == null)
            .ToArrayAsync(cancellationToken);
        foreach (var session in sessions) session.RevokedAt = DateTime.UtcNow;
        await identity.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> Me(ClaimsPrincipal principal, IdentityDbContext identity,
        CancellationToken cancellationToken)
    {
        var userId = UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var user = await identity.UserAccount.AsNoTracking().SingleOrDefaultAsync(u => u.UserId == userId, cancellationToken);
        if (user is null) return Results.NotFound();
        return Results.Ok(new { user.UserId, user.Email, user.Phone, user.DisplayName,
            user.AccountStatus, user.EmailVerifiedAt, user.PhoneVerifiedAt,
            Roles = await RolesFor(user.UserId, identity, cancellationToken) });
    }

    internal static async Task<string[]> RolesFor(Guid userId, IdentityDbContext identity, CancellationToken cancellationToken) =>
        await (from assignment in identity.UserRole.AsNoTracking()
               join role in identity.Role.AsNoTracking() on assignment.RoleId equals role.RoleId
               where assignment.UserId == userId && assignment.RevokedAt == null && role.IsActive == true && role.Code != null
               select role.Code!).ToArrayAsync(cancellationToken);

    internal static Guid? UserId(ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(value, out var id) ? id : null;
    }

    public sealed record RegisterRequest(string? Email, string? Password, string? DisplayName, string? Phone);
    public sealed record LoginRequest(string? Email, string? Password, string? DeviceLabel, string? MfaCode = null);
    public sealed record RefreshRequest(string? RefreshToken);
    public sealed record SessionTokens(string AccessToken, DateTime AccessTokenExpiresAt,
        string RefreshToken, Guid SessionId);
    public sealed record EmailRequest(string? Email);
    public sealed record ConfirmEmailRequest(string? Email, string? Code);
    public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);
    public sealed record ResetPasswordRequest(string? Email, string? Code, string? NewPassword);
}
