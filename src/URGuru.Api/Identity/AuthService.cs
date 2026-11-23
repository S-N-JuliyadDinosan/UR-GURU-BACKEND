using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Identity.Infrastructure;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Identity;

public sealed class AuthService(
    UserManager<ApplicationUser> users,
    URGuruDbContext db,
    AuthTokenIssuer tokens,
    IEmailNotificationSender email,
    JwtOptions options)
{
    public async Task<IResult> RegisterStudent(RegisterStudentRequest request, CancellationToken ct)
    {
        if (!ValidAccount(request.Email, request.Password, request.FullName) ||
            request.Grade is not (12 or 13) || request.StreamId == Guid.Empty ||
            !ValidMedium(request.Medium) || request.School?.Length > 200 || request.District?.Length > 100)
            return Results.BadRequest(new { error = "Invalid registration details." });
        if (!email.IsAvailable) return EmailUnavailable();

        var streamExists = await db.Streams.AnyAsync(s => s.Id == request.StreamId && s.IsActive &&
            (s.Code == "BIO" || s.Code == "MATHS"), ct);
        if (!streamExists) return Results.BadRequest(new { error = "Unsupported stream." });

        return await Register(request.Email, request.Password, request.FullName, UserRoles.Student,
            user => db.StudentProfiles.Add(new StudentProfile
            {
                Id = Guid.NewGuid(), UserId = user.Id, Grade = request.Grade,
                Medium = request.Medium.Trim(), StreamId = request.StreamId,
                School = request.School?.Trim() ?? "", District = request.District?.Trim() ?? ""
            }), ct);
    }

    public async Task<IResult> RegisterTeacher(RegisterTeacherRequest request, CancellationToken ct)
    {
        if (!ValidAccount(request.Email, request.Password, request.FullName) ||
            string.IsNullOrWhiteSpace(request.NicNumber) || request.NicNumber.Length > 20 ||
            request.Headline?.Length > 200)
            return Results.BadRequest(new { error = "Invalid registration details." });
        if (!email.IsAvailable) return EmailUnavailable();

        return await Register(request.Email, request.Password, request.FullName, UserRoles.Teacher,
            user => db.TeacherProfiles.Add(new TeacherProfile
            {
                Id = Guid.NewGuid(), UserId = user.Id, NicNumber = request.NicNumber.Trim(),
                Headline = request.Headline?.Trim() ?? "", VerificationStatus = VerificationStatus.Pending
            }), ct);
    }

    private async Task<IResult> Register(string address, string password, string fullName,
        string role, Action<ApplicationUser> addProfile, CancellationToken ct)
    {
        var normalized = address.Trim();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), Email = normalized, UserName = normalized,
            FullName = fullName.Trim(), EmailConfirmed = false
        };
        foreach (var validator in users.PasswordValidators)
        {
            if (!(await validator.ValidateAsync(users, user, password)).Succeeded)
                return Results.BadRequest(new { error = "Registration details do not meet the account requirements." });
        }
        if (await users.FindByEmailAsync(normalized) is not null) return Accepted();

        await using var tx = await StartTransaction(ct);
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            if (tx is not null) await tx.RollbackAsync(ct);
            if (created.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName")) return Accepted();
            return Results.BadRequest(new { error = "Registration details do not meet the account requirements." });
        }

        var assigned = await users.AddToRoleAsync(user, role);
        if (!assigned.Succeeded)
        {
            if (tx is not null) await tx.RollbackAsync(ct);
            else await users.DeleteAsync(user);
            throw new InvalidOperationException("Identity role seed is missing or could not be assigned.");
        }
        addProfile(user);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        await email.SendVerificationAsync(normalized, token, ct);
        return Accepted();
    }

    public async Task<IResult> Login(LoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            return InvalidCredentials();
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.IsActive || user.SuspendedAtUtc is not null || !user.EmailConfirmed ||
            await users.IsLockedOutAsync(user)) return InvalidCredentials();

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            return InvalidCredentials();
        }
        await users.ResetAccessFailedCountAsync(user);
        var refreshToken = AuthTokenIssuer.NewRefreshToken();
        var session = new UserSession
        {
            Id = Guid.NewGuid(), UserId = user.Id,
            RefreshTokenHash = AuthTokenIssuer.HashRefreshToken(refreshToken),
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddDays(options.RefreshTokenExpiryDays)
        };
        db.UserSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return Results.Ok(await Issue(user, session.Id, refreshToken, ct));
    }

    public async Task<IResult> Refresh(RefreshRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken) || request.RefreshToken.Length > 512)
            return InvalidCredentials();
        var hash = AuthTokenIssuer.HashRefreshToken(request.RefreshToken);
        await using var tx = await StartTransaction(ct);
        var session = await db.UserSessions.SingleOrDefaultAsync(s => s.RefreshTokenHash == hash, ct);
        if (session is null) return InvalidCredentials();

        if (session.RevokedAtUtc is not null)
        {
            await RevokeAll(session.UserId, ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return InvalidCredentials();
        }
        var user = await users.FindByIdAsync(session.UserId.ToString());
        if (session.ExpiresAtUtc <= DateTimeOffset.UtcNow || user is null || !user.IsActive ||
            user.SuspendedAtUtc is not null || !user.EmailConfirmed || await users.IsLockedOutAsync(user))
            return InvalidCredentials();

        var replacement = new UserSession
        {
            Id = Guid.NewGuid(), UserId = user.Id,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddDays(options.RefreshTokenExpiryDays)
        };
        var freshToken = AuthTokenIssuer.NewRefreshToken();
        replacement.RefreshTokenHash = AuthTokenIssuer.HashRefreshToken(freshToken);
        var changed = await RevokeOne(session.Id, ct);
        if (changed != 1)
        {
            await RevokeAll(user.Id, ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return InvalidCredentials();
        }
        session.ReplacedBySessionId = replacement.Id.ToString();
        db.UserSessions.Add(replacement);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return Results.Ok(await Issue(user, replacement.Id, freshToken, ct));
    }

    public async Task<IResult> Logout(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue(AuthTokenIssuer.SessionClaim), out var sessionId) ||
            !Guid.TryParse(principal.FindFirstValue("sub"), out var userId)) return InvalidCredentials();
        var session = await db.UserSessions.SingleOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, ct);
        if (session is null) return InvalidCredentials();
        await RevokeOne(sessionId, ct);
        return Results.NoContent();
    }

    public async Task<IResult> VerifyEmail(VerifyEmailRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email?.Trim() ?? "");
        if (user is null || string.IsNullOrWhiteSpace(request.Token)) return InvalidCredentials();
        var result = await users.ConfirmEmailAsync(user, request.Token);
        return result.Succeeded ? Results.NoContent() : InvalidCredentials();
    }

    public async Task<IResult> ResendVerification(EmailRequest request, CancellationToken ct)
    {
        if (!email.IsAvailable) return EmailUnavailable();
        var user = await users.FindByEmailAsync(request.Email?.Trim() ?? "");
        if (user is not null && user.IsActive && user.SuspendedAtUtc is null && !user.EmailConfirmed)
            await email.SendVerificationAsync(user.Email!, await users.GenerateEmailConfirmationTokenAsync(user), ct);
        return Accepted();
    }

    public async Task<IResult> ForgotPassword(EmailRequest request, CancellationToken ct)
    {
        if (!email.IsAvailable) return EmailUnavailable();
        var user = await users.FindByEmailAsync(request.Email?.Trim() ?? "");
        if (user is not null && user.IsActive && user.SuspendedAtUtc is null && user.EmailConfirmed)
            await email.SendPasswordResetAsync(user.Email!, await users.GeneratePasswordResetTokenAsync(user), ct);
        return Accepted();
    }

    public async Task<IResult> ResetPassword(ResetRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Token) ||
            string.IsNullOrWhiteSpace(request.NewPassword)) return Results.BadRequest();
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.IsActive || user.SuspendedAtUtc is not null)
            return Results.BadRequest(new { error = "Invalid reset request or password." });
        var result = await users.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded) return Results.BadRequest(new { error = "Invalid reset request or password." });
        await RevokeAll(user.Id, ct);
        return Results.NoContent();
    }

    private async Task<TokenResponse> Issue(ApplicationUser user, Guid sessionId, string refreshToken, CancellationToken ct)
    {
        var roles = await users.GetRolesAsync(user);
        var approved = roles.Contains(UserRoles.Teacher) &&
            await db.TeacherProfiles.AnyAsync(p => p.UserId == user.Id && p.VerificationStatus == VerificationStatus.Approved, ct);
        return tokens.Issue(user, roles.ToArray(), sessionId, approved, refreshToken);
    }

    private async Task<int> RevokeOne(Guid sessionId, CancellationToken ct)
    {
        if (db.Database.IsRelational())
            return await db.UserSessions.Where(s => s.Id == sessionId && s.RevokedAtUtc == null)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAtUtc, DateTimeOffset.UtcNow), ct);
        var session = await db.UserSessions.FindAsync([sessionId], ct);
        if (session is null || session.RevokedAtUtc is not null) return 0;
        session.RevokedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return 1;
    }

    private async Task RevokeAll(Guid userId, CancellationToken ct)
    {
        if (db.Database.IsRelational())
            await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAtUtc == null)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAtUtc, DateTimeOffset.UtcNow), ct);
        else
        {
            var sessions = await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAtUtc == null).ToListAsync(ct);
            foreach (var session in sessions) session.RevokedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<IDbContextTransaction?> StartTransaction(CancellationToken ct) =>
        db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;

    private static bool ValidAccount(string email, string password, string fullName) =>
        !string.IsNullOrWhiteSpace(email) && email.Length <= 256 && email.Contains('@') &&
        !string.IsNullOrWhiteSpace(password) && password.Length <= 256 &&
        !string.IsNullOrWhiteSpace(fullName) && fullName.Length <= 200;

    private static bool ValidMedium(string medium) =>
        medium is "Tamil" or "Sinhala" or "English";

    private static IResult Accepted() => Results.Accepted();
    private static IResult InvalidCredentials() => Results.Unauthorized();
    private static IResult EmailUnavailable() => Results.Problem(
        "Identity email delivery is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
}
