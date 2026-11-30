namespace URGuru.Modules.Profiles.Domain;

public enum VerificationStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public sealed class StudentProfile
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public int Grade { get; set; } // 12 or 13
    public string Medium { get; set; } = "Tamil"; // Tamil, Sinhala, English
    public Guid StreamId { get; set; }
    public string School { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}

public sealed class TeacherProfile
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Headline { get; set; } = string.Empty;
    public string Bio { get; set; } = string.Empty;
    public string NicNumber { get; set; } = string.Empty;
    public DateOnly? DateOfBirth { get; set; }
    public string ContactNumber { get; set; } = string.Empty;
    public string DistrictCity { get; set; } = string.Empty;
    public string NicCheckStatus { get; set; } = "NotChecked";
    public bool PossibleNicDuplicate { get; set; }
    public string ApplicationStage { get; set; } = "Incomplete";
    public string CurrentOccupation { get; set; } = string.Empty;
    public int? ExperienceMonths { get; set; }
    public string TeachingMedium { get; set; } = string.Empty;
    public DateTimeOffset? ApplicationSubmittedAtUtc { get; set; }
    public string? InformationRequest { get; set; }
    public int ApplicationVersion { get; set; }
    public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.Pending;
    public bool IsPublished { get; set; } = true;
    public DateTimeOffset? PublishedAtUtc { get; set; }
    public DateTimeOffset? VerifiedAtUtc { get; set; }
    public Guid? VerifiedByAdminId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public ICollection<TeacherIdentityDocument> IdentityDocuments { get; set; } = new List<TeacherIdentityDocument>();
    public ICollection<TeacherVerificationReview> VerificationReviews { get; set; } = new List<TeacherVerificationReview>();
}

public sealed class TeacherApplicationSubject
{
    public Guid TeacherProfileId { get; set; }
    public Guid SubjectId { get; set; }
}

public sealed class TeacherApplicationReview
{
    public Guid Id { get; set; }
    public Guid TeacherProfileId { get; set; }
    public Guid ReviewedByAdminId { get; set; }
    public string Decision { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset ReviewedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TeacherInterview
{
    public Guid Id { get; set; }
    public Guid TeacherProfileId { get; set; }
    public Guid ScheduledByHrId { get; set; }
    public DateTimeOffset ScheduledAtUtc { get; set; }
    public string MeetLink { get; set; } = string.Empty;
    public string Result { get; set; } = "Scheduled";
    public string Reason { get; set; } = string.Empty;
    public Guid? ResultByHrId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResultAtUtc { get; set; }
    public string NotificationStatus { get; set; } = "Pending";
}

public sealed class TeacherFinalReview
{
    public Guid Id { get; set; }
    public Guid TeacherProfileId { get; set; }
    public Guid ReviewedByAdminId { get; set; }
    public string Decision { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset ReviewedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public string NotificationStatus { get; set; } = "Pending";
}

public sealed class TeacherIdentityDocument
{
    public Guid Id { get; set; }
    public Guid TeacherProfileId { get; set; }
    public TeacherProfile TeacherProfile { get; set; } = null!;
    public string DocumentType { get; set; } = "NIC"; // NIC_Front, NIC_Back, Degree_Cert
    public string SecureStorageKey { get; set; } = string.Empty; // Protected key, never public URL
    public string ContentType { get; set; } = "application/pdf";
    public long FileSizeBytes { get; set; }
    public DateTimeOffset UploadedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TeacherVerificationReview
{
    public Guid Id { get; set; }
    public Guid TeacherProfileId { get; set; }
    public TeacherProfile TeacherProfile { get; set; } = null!;
    public Guid ReviewedByAdminId { get; set; }
    public VerificationStatus Status { get; set; }
    public string ReviewNotes { get; set; } = string.Empty;
    public DateTimeOffset ReviewedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
