namespace URGuru.Modules.Identity.Domain.Entities;

public sealed class UserAccount
{
    public Guid UserId { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? PasswordHash { get; set; }
    public string? AccountStatus { get; set; }
    public DateTime? CreatedAt { get; set; }
    public string? DisplayName { get; set; }
    public DateTime? EmailVerifiedAt { get; set; }
    public DateTime? PhoneVerifiedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeactivatedAt { get; set; }
    public DateTime? LockoutUntil { get; set; }
}
