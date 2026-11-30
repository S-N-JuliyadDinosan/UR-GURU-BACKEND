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
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }
    public byte[]? RowVersion { get; set; }

    public ICollection<LiveAttendance> Attendances { get; set; } = new List<LiveAttendance>();
    public ICollection<LiveSessionChangeLog> ChangeLogs { get; set; } = new List<LiveSessionChangeLog>();
    public ICollection<LiveSessionParticipantState> ParticipantStates { get; set; } = new List<LiveSessionParticipantState>();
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
    public string? ProviderJoinEventId { get; set; }
    public string? ProviderLeaveEventId { get; set; }
    public string? ClosedReason { get; set; }
    public bool IsReconciled { get; set; }
}

public sealed class LiveSessionChangeLog
{
    public Guid Id { get; set; }
    public Guid LiveSessionId { get; set; }
    public LiveSession LiveSession { get; set; } = null!;
    public Guid ActorUserId { get; set; }
    public string ChangeType { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public DateTimeOffset? PreviousStartAtUtc { get; set; }
    public DateTimeOffset? PreviousEndAtUtc { get; set; }
    public DateTimeOffset? NewStartAtUtc { get; set; }
    public DateTimeOffset? NewEndAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class LiveSessionParticipantState
{
    public Guid Id { get; set; }
    public Guid LiveSessionId { get; set; }
    public LiveSession LiveSession { get; set; } = null!;
    public Guid UserId { get; set; }
    public string Role { get; set; } = string.Empty;
    public bool CanScreenShare { get; set; }
    public bool IsRemoved { get; set; }
    public DateTimeOffset? RemovedAtUtc { get; set; }
    public string? RemovedReason { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UpdatedByUserId { get; set; }
}

public sealed class LiveWebhookEvent
{
    public Guid Id { get; set; }
    public string ProviderEventId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string? RoomName { get; set; }
    public string? ParticipantIdentity { get; set; }
    public Guid? LiveSessionId { get; set; }
    public string Outcome { get; set; } = string.Empty;
    public DateTimeOffset ReceivedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EventCreatedAtUtc { get; set; }
}
