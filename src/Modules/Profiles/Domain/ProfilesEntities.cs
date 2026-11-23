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
    public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.Pending;
    public DateTimeOffset? VerifiedAtUtc { get; set; }
    public Guid? VerifiedByAdminId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public ICollection<TeacherIdentityDocument> IdentityDocuments { get; set; } = new List<TeacherIdentityDocument>();
    public ICollection<TeacherVerificationReview> VerificationReviews { get; set; } = new List<TeacherVerificationReview>();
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
