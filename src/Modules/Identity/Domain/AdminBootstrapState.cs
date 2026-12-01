namespace URGuru.Modules.Identity.Domain;

public sealed class AdminBootstrapState
{
    public int Id { get; set; } = 1;
    public bool IsCompleted { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public Guid? InitialAdminUserId { get; set; }
    public string CompletionSource { get; set; } = string.Empty;
    public byte[] RowVersion { get; set; } = [];
}
