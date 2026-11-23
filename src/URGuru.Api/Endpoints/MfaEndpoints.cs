using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Infrastructure.Auth;
using URGuru.Modules.Identity.Domain.Entities;
using URGuru.Modules.Identity.Infrastructure.Persistence;

namespace URGuru.Api.Endpoints;

public static class MfaEndpoints
{
    public static IEndpointRouteBuilder MapMfaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth/mfa").WithTags("Multi-factor authentication")
            .RequireAuthorization();
        group.MapPost("/setup", Setup).WithName("IDE-017");
        group.MapPost("/confirm", Confirm).WithName("IDE-018");
        group.MapPost("/challenge", Challenge).WithName("IDE-019");
        group.MapPost("/verify", Verify).WithName("IDE-020");
        group.MapDelete("", Disable).WithName("IDE-021");
        group.MapPost("/recovery-codes/rotate", RotateRecoveryCodes).WithName("IDE-022");
        return app;
    }

    private static async Task<IResult> Setup(ClaimsPrincipal principal, IdentityDbContext identity,
        MfaService mfa, CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var user = await identity.UserAccount.SingleOrDefaultAsync(u => u.UserId == userId, cancellationToken);
        if (user is null) return Results.NotFound();
        var credential = await identity.MfaCredential.SingleOrDefaultAsync(m => m.UserId == userId, cancellationToken);
        if (credential?.EnabledAt is not null)
            return Results.Conflict(new { error = "MFA is already enabled." });
        var secret = mfa.NewSecret();
        credential ??= new MfaCredential { UserId = userId.Value, CreatedAt = DateTime.UtcNow };
        credential.ProtectedSecret = mfa.Protect(secret);
        if (identity.Entry(credential).State == EntityState.Detached) identity.MfaCredential.Add(credential);
        await identity.SaveChangesAsync(cancellationToken);
        var label = Uri.EscapeDataString(user.Email ?? userId.Value.ToString());
        return Results.Ok(new { secret, otpAuthUri = $"otpauth://totp/URGuru:{label}?secret={secret}&issuer=URGuru" });
    }

    private static async Task<IResult> Confirm(MfaCodeRequest request, ClaimsPrincipal principal,
        IdentityDbContext identity, MfaService mfa, CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var credential = await identity.MfaCredential.SingleOrDefaultAsync(m => m.UserId == userId, cancellationToken);
        if (credential is null || credential.EnabledAt is not null)
            return Results.Conflict(new { error = "Start MFA setup first." });
        if (!mfa.TryVerify(credential.ProtectedSecret, request.Code, out _))
            return Results.BadRequest(new { error = "Invalid MFA code." });
        credential.EnabledAt = DateTime.UtcNow;
        var codes = MfaService.NewRecoveryCodes();
        foreach (var code in codes)
            identity.MfaRecoveryCode.Add(new MfaRecoveryCode { RecoveryCodeId = Guid.NewGuid(),
                UserId = userId.Value, CodeHash = AuthSecurity.Sha256(code) });
        await identity.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { recoveryCodes = codes });
    }

    private static async Task<IResult> Challenge(ClaimsPrincipal principal, IdentityDbContext identity,
        CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null) return Results.Unauthorized();
        if (!await identity.MfaCredential.AnyAsync(m => m.UserId == userId && m.EnabledAt != null, cancellationToken))
            return Results.Conflict(new { error = "MFA is not enabled." });
        if (await CurrentSession(principal, identity, cancellationToken) is null) return Results.Unauthorized();
        var challenge = new AuthChallenge { ChallengeId = Guid.NewGuid(), UserId = userId.Value,
            Purpose = "MfaStepUp", CodeHash = AuthSecurity.Sha256(Convert.ToHexString(RandomNumberGenerator.GetBytes(32))),
            CreatedAt = DateTime.UtcNow, ExpiresAt = DateTime.UtcNow.AddMinutes(5) };
        identity.AuthChallenge.Add(challenge);
        await identity.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { challenge.ChallengeId, challenge.ExpiresAt });
    }

    private static async Task<IResult> Verify(MfaVerifyRequest request, ClaimsPrincipal principal,
        IdentityDbContext identity, MfaService mfa, LocalTokenIssuer issuer,
        CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var session = await CurrentSession(principal, identity, cancellationToken);
        if (session is null) return Results.Unauthorized();
        var challenge = await identity.AuthChallenge.SingleOrDefaultAsync(c =>
            c.ChallengeId == request.ChallengeId && c.UserId == userId && c.Purpose == "MfaStepUp",
            cancellationToken);
        if (challenge is null || challenge.ConsumedAt is not null || challenge.ExpiresAt <= DateTime.UtcNow ||
            challenge.AttemptCount >= 5)
            return Results.BadRequest(new { error = "Invalid or expired MFA challenge." });
        challenge.AttemptCount++;
        if (!await mfa.VerifyAsync(userId.Value, request.Code, identity, cancellationToken))
        {
            await identity.SaveChangesAsync(cancellationToken);
            return Results.BadRequest(new { error = "Invalid MFA code." });
        }
        challenge.ConsumedAt = DateTime.UtcNow;
        session.MfaVerifiedAt = DateTime.UtcNow;
        await identity.SaveChangesAsync(cancellationToken);
        var roles = await IdentityEndpoints.RolesFor(userId.Value, identity, cancellationToken);
        var token = issuer.Issue(userId.Value, session.SessionId, roles, mfaVerified: true);
        return Results.Ok(new { accessToken = token.Value, accessTokenExpiresAt = token.ExpiresAt });
    }

    private static async Task<IResult> Disable(ClaimsPrincipal principal, IdentityDbContext identity,
        CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null || !principal.HasClaim("amr", "mfa") ||
            await CurrentSession(principal, identity, cancellationToken) is null)
            return Results.Problem("Recent MFA verification is required.", statusCode: 403);
        var credential = await identity.MfaCredential.SingleOrDefaultAsync(m => m.UserId == userId, cancellationToken);
        if (credential is null) return Results.NotFound();
        identity.MfaCredential.Remove(credential);
        identity.MfaRecoveryCode.RemoveRange(await identity.MfaRecoveryCode.Where(r => r.UserId == userId)
            .ToArrayAsync(cancellationToken));
        foreach (var session in await identity.AuthSession.Where(s => s.UserId == userId && s.RevokedAt == null)
                     .ToArrayAsync(cancellationToken)) session.RevokedAt = DateTime.UtcNow;
        await identity.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RotateRecoveryCodes(ClaimsPrincipal principal,
        IdentityDbContext identity, CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null || !principal.HasClaim("amr", "mfa") ||
            await CurrentSession(principal, identity, cancellationToken) is null)
            return Results.Problem("Recent MFA verification is required.", statusCode: 403);
        if (!await identity.MfaCredential.AnyAsync(m => m.UserId == userId && m.EnabledAt != null, cancellationToken))
            return Results.Conflict(new { error = "MFA is not enabled." });
        identity.MfaRecoveryCode.RemoveRange(await identity.MfaRecoveryCode.Where(r => r.UserId == userId)
            .ToArrayAsync(cancellationToken));
        var codes = MfaService.NewRecoveryCodes();
        foreach (var code in codes)
            identity.MfaRecoveryCode.Add(new MfaRecoveryCode { RecoveryCodeId = Guid.NewGuid(),
                UserId = userId.Value, CodeHash = AuthSecurity.Sha256(code) });
        await identity.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { recoveryCodes = codes });
    }

    private static async Task<AuthSession?> CurrentSession(ClaimsPrincipal principal,
        IdentityDbContext identity, CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null || !Guid.TryParse(principal.FindFirstValue("sid"), out var sessionId)) return null;
        return await identity.AuthSession.SingleOrDefaultAsync(s => s.SessionId == sessionId &&
            s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > DateTime.UtcNow, cancellationToken);
    }

    public sealed record MfaCodeRequest(string? Code);
    public sealed record MfaVerifyRequest(Guid ChallengeId, string? Code);
}
