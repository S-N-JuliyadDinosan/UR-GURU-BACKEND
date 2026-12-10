namespace URGuru.Api.Admin;

public sealed record AdminPagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

// MVP-13-001
public sealed record PendingTeacherVerificationItemDto(
    Guid TeacherProfileId,
    Guid UserId,
    string FullName,
    string ApplicationStage,
    string VerificationStatus,
    string NicCheckStatus,
    bool PossibleNicDuplicate,
    DateTimeOffset? ApplicationSubmittedAtUtc,
    DateTimeOffset CreatedAtUtc);

// MVP-13-002
public sealed record AdminVerificationDocumentDto(
    Guid DocumentId,
    string DocumentType,
    string ContentType,
    long FileSizeBytes,
    DateTimeOffset UploadedAtUtc,
    string SecureImagePath);

public sealed record AdminTeacherPrecheckRecordDto(
    Guid Id,
    string Decision,
    string Reason,
    Guid ReviewedByAdminId,
    DateTimeOffset ReviewedAtUtc);

public sealed record AdminTeacherInterviewRecordDto(
    Guid Id,
    DateTimeOffset ScheduledAtUtc,
    string Result,
    string Reason,
    Guid ScheduledByHrId,
    Guid? ResultByHrId,
    DateTimeOffset? ResultAtUtc);

public sealed record AdminTeacherFinalReviewRecordDto(
    Guid Id,
    string Decision,
    string Reason,
    Guid ReviewedByAdminId,
    DateTimeOffset ReviewedAtUtc,
    string NotificationStatus);

public sealed record TeacherVerificationEvidenceResponse(
    Guid TeacherProfileId,
    Guid UserId,
    string FullName,
    string ApplicationStage,
    string VerificationStatus,
    bool IsPublished,
    string NicCheckStatus,
    bool PossibleNicDuplicate,
    string MaskedNic,
    DateOnly? DateOfBirth,
    string DistrictCity,
    string CurrentOccupation,
    int? ExperienceMonths,
    string TeachingMedium,
    IReadOnlyList<Guid> SubjectIds,
    DateTimeOffset? ApplicationSubmittedAtUtc,
    string? InformationRequest,
    int ApplicationVersion,
    IReadOnlyList<AdminVerificationDocumentDto> Documents,
    IReadOnlyList<AdminTeacherPrecheckRecordDto> PrecheckHistory,
    IReadOnlyList<AdminTeacherInterviewRecordDto> InterviewHistory,
    IReadOnlyList<AdminTeacherFinalReviewRecordDto> FinalReviewHistory);

// MVP-13-004
public sealed record SetPublicationStatusRequest(bool IsPublished, string Reason);
public sealed record SetClassPublicationRequest(bool IsPublished, string Reason, int? ReviewedHourlyRate = null);

public sealed record TeacherPublicationResponse(
    Guid TeacherProfileId,
    bool IsPublished,
    DateTimeOffset? PublishedAtUtc,
    string VerificationStatus);

// MVP-13-005
public sealed record ClassPublicationResponse(
    Guid ClassId,
    Guid TeacherProfileId,
    string Status,
    bool IsPublished,
    DateTimeOffset UpdatedAtUtc);

// MVP-13-006
public sealed record PendingDemoItemDto(
    Guid DemoId,
    Guid ClassOfferingId,
    string ClassTitle,
    Guid TeacherProfileId,
    string TeacherName,
    string Title,
    string Description,
    string ContentType,
    long FileSizeBytes,
    int DurationSeconds,
    string ProcessingStatus,
    string ModerationStatus,
    bool RightsDeclared,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UploadedAtUtc);

// MVP-13-007
public sealed record DemoDecisionRequest(string Decision, string Reason);

public sealed record DemoDecisionResponse(
    Guid DemoId,
    string ModerationStatus,
    DateTimeOffset? PublishedAtUtc,
    Guid ReviewedByAdminId,
    DateTimeOffset ReviewedAtUtc,
    string? RejectionReason);

// MVP-13-008
public sealed record AdjustBatchCapacityRequest(int Capacity, string Reason);

public sealed record BatchCapacityResponse(
    Guid BatchId,
    int PreviousCapacity,
    int Capacity,
    int ConfirmedSeats,
    DateTimeOffset UpdatedAtUtc);

// MVP-13-009
public sealed record RefundDecisionRequest(string Decision, string Reason);

public sealed record RefundResponse(
    Guid RefundId,
    Guid OrderId,
    Guid PaymentId,
    decimal Amount,
    string Status,
    Guid? ReviewedByAdminId,
    DateTimeOffset? ReviewedAtUtc,
    string? ReviewReason,
    string? ExternalReference,
    decimal? ActualRefundedAmount,
    string? CurrencyCode,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? ProcessedAtUtc);

// MVP-13-010
public sealed record RecordRefundCompletionRequest(
    string ExternalReference,
    decimal ActualAmount,
    string CurrencyCode,
    DateTimeOffset CompletedAtUtc,
    string Reason);

// MVP-13-011
public sealed record CreateManualPayoutRequest(
    Guid TeacherProfileId,
    decimal Amount,
    string CurrencyCode,
    string? Reference,
    string Reason,
    string? IdempotencyKey);

public sealed record ManualPayoutResponse(
    Guid PayoutId,
    Guid TeacherProfileId,
    decimal Amount,
    string CurrencyCode,
    string Status,
    string? Reference,
    Guid? ApprovedByAdminId,
    DateTimeOffset CreatedAtUtc);

// MVP-13-012
public sealed record ChangeUserStatusRequest(string Action, string Reason);

public sealed record UserStatusResponse(
    Guid UserId,
    bool IsActive,
    DateTimeOffset? SuspendedAtUtc,
    string? SuspensionReason,
    int RevokedSessionCount);
