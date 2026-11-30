namespace URGuru.Modules.Profiles.Domain;

/// <summary>
/// Parent/guardian contact for a student (ERD: GuardianContact). Personal values are stored encrypted
/// (application-level data protection); only admins with a lawful purpose can read them.
/// </summary>
public sealed class GuardianContact
{
    public Guid Id { get; set; }
    public Guid StudentProfileId { get; set; }
    public string FullNameEncrypted { get; set; } = string.Empty;
    public string RelationshipCode { get; set; } = "Parent"; // Mother, Father, Guardian, Other
    public string? PhoneEncrypted { get; set; }
    public string? EmailEncrypted { get; set; }
    public string PreferredContactMethod { get; set; } = "Phone"; // Phone, Email
    public bool IsPrimary { get; set; }
    public DateTimeOffset? VerifiedAtUtc { get; set; }
    public string ConsentContactStatus { get; set; } = "NotRecorded"; // NotRecorded, Granted, Revoked
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; set; }
    /// <summary>Soft removal keeps consent evidence and audit references intact.</summary>
    public DateTimeOffset? RemovedAtUtc { get; set; }
    /// <summary>Suspended contacts stay on record but must not be contacted.</summary>
    public DateTimeOffset? SuspendedAtUtc { get; set; }
    public string? SuspensionReason { get; set; }
    public ICollection<ConsentRecord> Consents { get; set; } = new List<ConsentRecord>();
}

/// <summary>Consent evidence captured from a guardian for a purpose and policy version (ERD: ConsentRecord).</summary>
public sealed class ConsentRecord
{
    public Guid Id { get; set; }
    public Guid GuardianContactId { get; set; }
    public GuardianContact GuardianContact { get; set; } = null!;
    public Guid StudentProfileId { get; set; }
    public string PurposeCode { get; set; } = string.Empty; // e.g. PlatformUse, LiveClasses, Communications
    public string PolicyVersion { get; set; } = string.Empty;
    public string CapturedByMethod { get; set; } = "Admin"; // Admin, Phone, Paper, Online
    public string? EvidenceRef { get; set; }
    public string ConsentStatus { get; set; } = "Granted"; // Granted, Revoked
    public Guid RecordedByUserId { get; set; }
    public DateTimeOffset GrantedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public string? RevocationReason { get; set; }
}
