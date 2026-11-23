namespace URGuru.Modules.Identity.Domain.Entities;

public sealed class MfaCredential
{
    public Guid UserId { get; set; }
    public string ProtectedSecret { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? EnabledAt { get; set; }
}
