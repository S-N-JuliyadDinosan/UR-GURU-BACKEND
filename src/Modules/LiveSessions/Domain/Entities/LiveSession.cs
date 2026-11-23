namespace URGuru.Modules.LiveSessions.Domain.Entities;

public sealed class LiveSession
{
    public Guid SessionId { get; set; }
    public Guid? BatchId { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
    public string? ProviderRef { get; set; }
    public string? Status { get; set; }
    public string? Title { get; set; }
    public string? ProviderCode { get; set; }
    public DateTime? JoinOpensAt { get; set; }
    public DateTime? JoinClosesAt { get; set; }
    public string? CancellationReasonCode { get; set; }
    public string? RecordingPolicyCode { get; set; }
    public DateTime? CreatedAt { get; set; }
}
