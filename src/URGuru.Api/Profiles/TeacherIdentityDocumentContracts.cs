namespace URGuru.Api.Profiles;

public sealed record TeacherIdentityDocumentResponse(
    Guid DocumentId,
    string DocumentType,
    string ContentType,
    long FileSizeBytes,
    DateTimeOffset UploadedAtUtc);
