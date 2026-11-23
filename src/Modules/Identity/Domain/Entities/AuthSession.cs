namespace URGuru.Modules.Identity.Domain.Entities;

public sealed class AuthSession
{
    public Guid SessionId { get; set; }
    public Guid UserId { get; set; }
    public string RefreshTokenHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public DateTime? MfaVerifiedAt { get; set; }
    public string? DeviceLabel { get; set; }
}
