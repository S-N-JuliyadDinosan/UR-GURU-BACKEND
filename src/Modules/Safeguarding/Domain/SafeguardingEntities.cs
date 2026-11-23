namespace URGuru.Modules.Safeguarding.Domain;

public enum SupportCaseType
{
    HelpRequest = 0,
    Complaint = 1,
    Safeguarding = 2
}

public enum SupportCasePriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

public enum SupportCaseStatus
{
    Open = 0,
    UnderReview = 1,
    Escalated = 2,
    Resolved = 3,
    Closed = 4
}

public sealed class SupportCase
{
    public Guid Id { get; set; }
    public Guid ReporterUserId { get; set; }
    public SupportCaseType CaseType { get; set; } = SupportCaseType.HelpRequest;
    public SupportCasePriority Priority { get; set; } = SupportCasePriority.Medium;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public SupportCaseStatus Status { get; set; } = SupportCaseStatus.Open;
    public Guid? AssignedAdminId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }

    public ICollection<SupportCaseAction> Actions { get; set; } = new List<SupportCaseAction>();
}

public sealed class SupportCaseAction
{
    public Guid Id { get; set; }
    public Guid SupportCaseId { get; set; }
    public SupportCase SupportCase { get; set; } = null!;
    public Guid ActorUserId { get; set; }
    public string ActionType { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
