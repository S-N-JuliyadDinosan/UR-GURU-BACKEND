namespace URGuru.Api.Admin;

// Supporting UI Read Contracts (separate from MVP-13-001..012)

public sealed record AdminTeacherDirectoryItemDto(
    Guid TeacherProfileId,
    Guid UserId,
    string FullName,
    string Headline,
    string VerificationStatus,
    bool IsPublished,
    bool UserIsActive,
    DateTimeOffset? SuspendedAtUtc,
    string TeachingMedium,
    IReadOnlyList<string> Subjects,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminTeacherDetailResponse(
    Guid TeacherProfileId,
    Guid UserId,
    string FullName,
    string Email,
    string Headline,
    string Bio,
    string DistrictCity,
    string CurrentOccupation,
    int? ExperienceMonths,
    string TeachingMedium,
    string ApplicationStage,
    string VerificationStatus,
    bool IsPublished,
    DateTimeOffset? PublishedAtUtc,
    bool UserIsActive,
    DateTimeOffset? SuspendedAtUtc,
    IReadOnlyList<string> Subjects,
    int ClassCount,
    int PublishedClassCount,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminClassListItemDto(
    Guid ClassId,
    Guid TeacherProfileId,
    string TeacherName,
    string Title,
    int Grade,
    string Medium,
    string Status,
    bool TeacherApproved,
    bool TeacherPublished,
    bool TeacherActive,
    int BatchCount,
    IReadOnlyList<string> Subjects,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminBatchDetailDto(
    Guid BatchId,
    string BatchName,
    int Capacity,
    int ConfirmedSeats,
    int ActiveReservations,
    int RemainingSeats,
    string Status,
    DateOnly StartsOn,
    DateOnly EndsOn,
    DateTimeOffset? UpdatedAtUtc);

public sealed record AdminClassDetailResponse(
    Guid ClassId,
    Guid TeacherProfileId,
    string TeacherName,
    string Title,
    string Description,
    int Grade,
    string Medium,
    string Status,
    bool TeacherApproved,
    bool TeacherPublished,
    bool TeacherActive,
    IReadOnlyList<string> Subjects,
    int TotalActiveEnrollments,
    IReadOnlyList<AdminBatchDetailDto> Batches,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    int? ProposedHourlyRate);

public sealed record AdminDemoDetailResponse(
    Guid DemoId,
    Guid ClassOfferingId,
    string ClassTitle,
    string ClassStatus,
    Guid TeacherProfileId,
    string TeacherName,
    bool TeacherApproved,
    bool TeacherPublished,
    string Title,
    string Description,
    string ContentType,
    long FileSizeBytes,
    int DurationSeconds,
    string ProcessingStatus,
    string ModerationStatus,
    bool RightsDeclared,
    string? RightsEvidence,
    Guid? ReviewedByAdminId,
    DateTimeOffset? ReviewedAtUtc,
    string? RejectionReason,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UploadedAtUtc,
    string StreamPath);

public sealed record AdminRefundListItemDto(
    Guid RefundId,
    Guid OrderId,
    Guid PaymentId,
    string StudentName,
    decimal Amount,
    decimal PaymentAmount,
    string CurrencyCode,
    string Status,
    string Reason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    DateTimeOffset? ProcessedAtUtc);

public sealed record AdminRefundDetailResponse(
    Guid RefundId,
    Guid OrderId,
    string OrderStatus,
    decimal OrderAmount,
    Guid PaymentId,
    string PaymentStatus,
    decimal PaymentAmount,
    string PaymentCurrencyCode,
    string ProviderName,
    string ProviderTransactionId,
    Guid RequestedByUserId,
    string StudentName,
    string Reason,
    decimal Amount,
    string Status,
    Guid? ReviewedByAdminId,
    DateTimeOffset? ReviewedAtUtc,
    string? ReviewReason,
    string? ExternalReference,
    decimal? ActualRefundedAmount,
    string? CurrencyCode,
    DateTimeOffset? CompletedAtUtc,
    Guid? CompletedByAdminId,
    DateTimeOffset? ProcessedAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminPayoutListItemDto(
    Guid PayoutId,
    Guid TeacherProfileId,
    string TeacherName,
    decimal Amount,
    string CurrencyCode,
    string Status,
    string? Reference,
    string? Reason,
    Guid? ApprovedByAdminId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ProcessedAtUtc);

public sealed record AdminTeacherPayoutEligibilityResponse(
    Guid TeacherProfileId,
    string TeacherName,
    bool TeacherActive,
    decimal EligibleUnheldEarnings,
    decimal RefundHeldEarnings,
    decimal PendingPayoutInstructions,
    decimal AvailableForInstruction,
    string CurrencyCode);

public sealed record AdminUserListItemDto(
    Guid UserId,
    string FullName,
    string Email,
    IReadOnlyList<string> Roles,
    bool IsActive,
    bool EmailConfirmed,
    DateTimeOffset? SuspendedAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminUserDetailResponse(
    Guid UserId,
    string FullName,
    string Email,
    IReadOnlyList<string> Roles,
    bool IsActive,
    bool EmailConfirmed,
    DateTimeOffset? SuspendedAtUtc,
    string? SuspensionReason,
    DateTimeOffset CreatedAtUtc,
    Guid? TeacherProfileId,
    string? TeacherVerificationStatus,
    bool? TeacherIsPublished);

public sealed record AdminAuditLogItemDto(
    Guid Id,
    Guid? ActorUserId,
    string ActorName,
    string ActionType,
    string EntityType,
    string EntityId,
    string Description,
    string? CorrelationId,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminAuditLogDetailResponse(
    Guid Id,
    Guid? ActorUserId,
    string ActorName,
    string ActionType,
    string EntityType,
    string EntityId,
    string Description,
    string? BeforeData,
    string? AfterData,
    string? CorrelationId,
    DateTimeOffset CreatedAtUtc);
