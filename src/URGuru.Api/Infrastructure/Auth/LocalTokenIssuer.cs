using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace URGuru.Api.Infrastructure.Auth;

public sealed class LocalTokenIssuer
{
    private readonly SymmetricSecurityKey _key;
    private readonly string _issuer;
    private readonly string _audience;

    public LocalTokenIssuer(IConfiguration configuration, IHostEnvironment environment)
    {
        var configuredKey = configuration["Authentication:LocalSigningKey"];
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            if (!environment.IsDevelopment())
                throw new InvalidOperationException("Authentication:LocalSigningKey must be configured outside development.");
            _key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(64));
        }
        else
        {
            var bytes = Encoding.UTF8.GetBytes(configuredKey);
            if (bytes.Length < 32)
                throw new InvalidOperationException("Authentication:LocalSigningKey must be at least 32 UTF-8 bytes.");
            _key = new SymmetricSecurityKey(bytes);
        }
        _issuer = string.IsNullOrWhiteSpace(configuration["Authentication:Issuer"])
            ? "URGuru" : configuration["Authentication:Issuer"]!;
        _audience = string.IsNullOrWhiteSpace(configuration["Authentication:Audience"])
            ? "URGuru.Api" : configuration["Authentication:Audience"]!;
    }

    public TokenValidationParameters ValidationParameters => new()
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = _key,
        ValidateIssuer = true,
        ValidIssuer = _issuer,
        ValidateAudience = true,
        ValidAudience = _audience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = ClaimTypes.NameIdentifier,
        RoleClaimType = ClaimTypes.Role
    };

    public AccessToken Issue(Guid userId, Guid sessionId, IReadOnlyCollection<string> roles, bool mfaVerified = false)
    {
        var expires = DateTime.UtcNow.AddMinutes(15);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("sid", sessionId.ToString()),
            new("amr", mfaVerified ? "mfa" : "pwd")
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        var token = new JwtSecurityToken(_issuer, _audience, claims,
            notBefore: DateTime.UtcNow, expires: expires,
            signingCredentials: new SigningCredentials(_key, SecurityAlgorithms.HmacSha256));
        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public sealed record AccessToken(string Value, DateTime ExpiresAt);
}
