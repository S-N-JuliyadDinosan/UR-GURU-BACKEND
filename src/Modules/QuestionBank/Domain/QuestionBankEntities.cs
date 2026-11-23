namespace URGuru.Modules.QuestionBank.Domain;

public sealed class ExternalQuestionSource
{
    public Guid Id { get; set; }
    public string ProviderCode { get; set; } = "EXAM_MUNNODI";
    public string DisplayName { get; set; } = "Exam Munnodi External Question Provider";
    public bool IsActive { get; set; } = true;
    public string PermissionStatus { get; set; } = "PendingReview";
    public string? PermissionReference { get; set; }
    public DateTimeOffset? PermissionReviewedAtUtc { get; set; }
    public string AllowedCachingPolicy { get; set; } = "ReferenceOnly"; // ReferenceOnly, MetadataOnly, SnapshotAllowed
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
