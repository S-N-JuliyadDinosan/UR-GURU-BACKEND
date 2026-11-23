namespace URGuru.Modules.Identity.Domain.Entities;

public sealed class MfaRecoveryCode
{
    public Guid RecoveryCodeId { get; set; }
    public Guid UserId { get; set; }
    public string CodeHash { get; set; } = string.Empty;
    public DateTime? UsedAt { get; set; }
}
