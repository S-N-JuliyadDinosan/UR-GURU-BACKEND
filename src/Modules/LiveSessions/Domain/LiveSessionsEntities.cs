namespace URGuru.Modules.LiveSessions.Domain;

public enum LiveSessionStatus
{
    Scheduled = 0,
    Active = 1,
    Completed = 2,
    Cancelled = 3
}

public sealed class LiveSession
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset ScheduledStartAtUtc { get; set; }
    public DateTimeOffset ScheduledEndAtUtc { get; set; }
    public string ProviderName { get; set; } = "LiveKit";
    public string? ProviderSessionId { get; set; }
    public LiveSessionStatus Status { get; set; } = LiveSessionStatus.Scheduled;
    public DateTimeOffset? ActualStartAtUtc { get; set; }
    public DateTimeOffset? ActualEndAtUtc { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancellationReason { get; set; }
    /// <summary>Admin review flag (incident/quality); does not change the session status.</summary>
    public DateTimeOffset? FlaggedAtUtc { get; set; }
    public string? FlagReason { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public ICollection<LiveAttendance> Attendances { get; set; } = new List<LiveAttendance>();
}

public sealed class LiveAttendance
{
    public Guid Id { get; set; }
    public Guid LiveSessionId { get; set; }
    public LiveSession LiveSession { get; set; } = null!;
    public Guid StudentId { get; set; }
    public DateTimeOffset JoinedAtUtc { get; set; }
    public DateTimeOffset? LeftAtUtc { get; set; }
    public string? ProviderParticipantId { get; set; }
    public int? DurationSeconds { get; set; }
}
