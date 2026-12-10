namespace URGuru.Modules.Community.Domain;

public enum ForumStatus
{
    Active = 0,
    Flagged = 1,
    Hidden = 2,
    Deleted = 3
}

public enum ForumReportStatus
{
    Pending = 0,
    Reviewed = 1,
    Dismissed = 2,
    Actioned = 3
}

public sealed class ForumPost
{
    public Guid Id { get; set; }
    public Guid SubjectId { get; set; }
    public Guid AuthorUserId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public ForumStatus Status { get; set; } = ForumStatus.Active;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public ICollection<ForumComment> Comments { get; set; } = new List<ForumComment>();
}

public sealed class ForumComment
{
    public Guid Id { get; set; }
    public Guid ForumPostId { get; set; }
    public ForumPost ForumPost { get; set; } = null!;
    public Guid AuthorUserId { get; set; }
    public Guid? ParentCommentId { get; set; }
    public ForumComment? ParentComment { get; set; }
    public string Content { get; set; } = string.Empty;
    public ForumStatus Status { get; set; } = ForumStatus.Active;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public ICollection<ForumComment> Replies { get; set; } = new List<ForumComment>();
}

public sealed class ForumReport
{
    public Guid Id { get; set; }
    public Guid ReportedByUserId { get; set; }
    public Guid? ForumPostId { get; set; }
    public ForumPost? ForumPost { get; set; }
    public Guid? ForumCommentId { get; set; }
    public ForumComment? ForumComment { get; set; }
    public string Reason { get; set; } = string.Empty;
    public ForumReportStatus Status { get; set; } = ForumReportStatus.Pending;
    public Guid? ReviewedByAdminId { get; set; }
    public DateTimeOffset? ReviewedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
