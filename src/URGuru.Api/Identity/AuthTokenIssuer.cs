using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Identity.Infrastructure;

namespace URGuru.Api.Identity;

public sealed class AuthTokenIssuer(JwtOptions options, byte[] signingKey)
{
    public const string SessionClaim = "sid";
    public const string ActiveClaim = "is_active";
    public const string TeacherVerifiedClaim = "teacher_verified";
    public const string SecurityStampClaim = "security_stamp";

    public TokenResponse Issue(ApplicationUser user, IReadOnlyCollection<string> roles,
        Guid sessionId, bool teacherVerified, string refreshToken)
    {
        var expires = DateTimeOffset.UtcNow.AddMinutes(options.ExpiryMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(SessionClaim, sessionId.ToString()),
            new(SecurityStampClaim, HashSecurityStamp(user.SecurityStamp)),
            new(ActiveClaim, "true"),
            new(TeacherVerifiedClaim, teacherVerified ? "true" : "false")
        };
        claims.AddRange(roles.Select(role => new Claim("role", role)));

        var jwt = new JwtSecurityToken(options.Issuer, options.Audience, claims,
            notBefore: DateTime.UtcNow, expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(signingKey), SecurityAlgorithms.HmacSha256));
        return new TokenResponse(new JwtSecurityTokenHandler().WriteToken(jwt), refreshToken, expires);
    }

    public static string NewRefreshToken() =>
        Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));

    public static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static string HashSecurityStamp(string? stamp) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp ?? string.Empty)));
}
