namespace URGuru.Modules.Notifications.Domain;

public enum AnnouncementStatus
{
    Draft = 0,
    Published = 1,
    Archived = 2
}

/// <summary>Platform announcement; publishing fans out in-app notifications to the audience.</summary>
public sealed class Announcement
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string Audience { get; set; } = "All"; // All, Students, Tutors
    public AnnouncementStatus Status { get; set; } = AnnouncementStatus.Draft;
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }
    public DateTimeOffset? PublishedAtUtc { get; set; }
    public int RecipientCount { get; set; }
}

/// <summary>Admin ↔ tutor conversation (one thread per tutor).</summary>
public sealed class TutorMessage
{
    public Guid Id { get; set; }
    public Guid TeacherProfileId { get; set; }
    public Guid SenderUserId { get; set; }
    public bool FromAdmin { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadAtUtc { get; set; }
}

/// <summary>Simple key/value platform settings managed by admins.</summary>
public sealed class PlatformSetting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public Guid? UpdatedByUserId { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Notification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? RelatedEntityType { get; set; }
    public Guid? RelatedEntityId { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadAtUtc { get; set; }
}
