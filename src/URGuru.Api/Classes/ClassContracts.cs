using System.Text.Json.Serialization;

namespace URGuru.Api.Classes;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateClassOfferingRequest(
    string? Title,
    string? Description,
    int Grade,
    string? Medium,
    Guid[]? SubjectIds,
    int? ProposedHourlyRate = null
);

public sealed record UpdateClassOfferingRequest(
    string? Title,
    string? Description,
    int? Grade,
    string? Medium,
    Guid[]? SubjectIds
);

public sealed record UpdateClassBatchRequest(
    string? BatchName,
    int? Capacity,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    CreateBatchScheduleRequest[]? Schedules,
    string? Status
);

public sealed record ClassOfferingResponse(
    Guid Id,
    Guid TeacherProfileId,
    string Title,
    string Description,
    int Grade,
    string Medium,
    string Status,
    Guid[] SubjectIds,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    int? ProposedHourlyRate = null
);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);

public sealed record PublicTeacherDto(
    Guid Id,
    string Name,
    string Headline,
    string Bio
);

public sealed record PublicClassSubjectDto(
    Guid Id,
    string Name
);

public sealed record PublicClassOfferingResponse(
    Guid Id,
    string Title,
    string Description,
    int Grade,
    string Medium,
    PublicTeacherDto Teacher,
    IReadOnlyList<PublicClassSubjectDto> Subjects,
    bool HasDemoVideo,
    DateTimeOffset CreatedAtUtc
);

public sealed record PublicDemoVideoDto(
    Guid Id,
    string Title,
    string Description,
    int DurationSeconds
);

public sealed record PublicClassOfferingDetailResponse(
    Guid Id,
    string Title,
    string Description,
    int Grade,
    string Medium,
    PublicTeacherDto Teacher,
    IReadOnlyList<PublicClassSubjectDto> Subjects,
    IReadOnlyList<PublicDemoVideoDto> DemoVideos,
    bool HasDemoVideo,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc
);

public sealed record PublicBatchScheduleDto(
    Guid Id,
    string DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string TimeZoneId,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo
);

public sealed record PublicClassBatchResponse(
    Guid Id,
    Guid ClassOfferingId,
    string BatchName,
    string Status,
    int Capacity,
    int OccupiedSeats,
    int ReservedSeats,
    int AvailableSeats,
    DateOnly StartsOn,
    DateOnly EndsOn,
    IReadOnlyList<PublicBatchScheduleDto> Schedules
);

public sealed record BatchPricingBreakdownDto(
    bool IsAvailable,
    string? Currency,
    decimal? HourlyRate,
    decimal BillableHours,
    int TotalSessions,
    decimal? CalculatedFee,
    DateOnly? PeriodStartsOn,
    DateOnly? PeriodEndsOn,
    string? UnavailabilityReason
);

public sealed record PublicBatchSessionDateDto(DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, string TimeZoneId);

public sealed record PublicBatchDetailResponse(
    Guid Id,
    Guid ClassOfferingId,
    string BatchName,
    string Status,
    int Capacity,
    int OccupiedSeats,
    int ReservedSeats,
    int AvailableSeats,
    DateOnly StartsOn,
    DateOnly EndsOn,
    IReadOnlyList<PublicBatchScheduleDto> Schedules,
    BatchPricingBreakdownDto Pricing,
    IReadOnlyList<PublicBatchSessionDateDto>? SessionDates = null
);

public sealed record StudentClassSummaryDto(
    Guid Id,
    string Title,
    int Grade,
    string Medium,
    string Status
);

public sealed record StudentBatchSummaryDto(
    Guid Id,
    string BatchName,
    string Status,
    int Capacity,
    DateOnly StartsOn,
    DateOnly EndsOn,
    IReadOnlyList<PublicBatchScheduleDto> Schedules
);

public sealed record StudentEnrollmentResponse(
    Guid Id,
    string Status,
    DateTimeOffset EnrolledAtUtc,
    DateTimeOffset AccessStartsAtUtc,
    DateTimeOffset? AccessEndsAtUtc,
    bool IsAccessActive,
    StudentClassSummaryDto Class,
    StudentBatchSummaryDto Batch,
    PublicTeacherDto Teacher
);

public sealed record TeacherBatchStudentDto(
    Guid EnrollmentId,
    Guid StudentId,
    string DisplayName,
    string Status,
    DateTimeOffset EnrolledAtUtc,
    DateTimeOffset AccessStartsAtUtc,
    DateTimeOffset? AccessEndsAtUtc,
    bool IsAccessActive
);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateClassBatchRequest(
    string? BatchName,
    int? Capacity,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    CreateBatchScheduleRequest[]? Schedules
);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateBatchScheduleRequest(
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    DayOfWeek DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string? TimeZoneId,
    DateOnly? EffectiveFrom,
    DateOnly? EffectiveTo
);

public sealed record ClassBatchResponse(
    Guid Id,
    Guid ClassOfferingId,
    string BatchName,
    int Capacity,
    string Status,
    DateOnly StartsOn,
    DateOnly EndsOn,
    IReadOnlyList<BatchScheduleResponse> Schedules,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc
);

public sealed record BatchScheduleResponse(
    Guid Id,
    Guid BatchId,
    string DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string TimeZoneId,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo
);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RescheduleBatchRequest(
    string? Reason,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    CreateBatchScheduleRequest[]? Schedules
);

public sealed record RescheduledBatchScheduleDto(
    Guid Id,
    string DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string TimeZoneId,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo
);

public sealed record RescheduleBatchResponse(
    Guid BatchId,
    string BatchName,
    string Status,
    DateOnly StartsOn,
    DateOnly EndsOn,
    IReadOnlyList<RescheduledBatchScheduleDto> Schedules,
    string Reason,
    int NotifiedStudentCount,
    int AffectedFutureSessionsCount,
    decimal PreviousTeachingHours,
    decimal NewTeachingHours,
    decimal HoursDelta,
    string FinancialReconciliationStatus,
    DateTimeOffset RescheduledAtUtc
);
