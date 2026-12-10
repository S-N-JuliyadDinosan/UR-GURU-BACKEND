namespace URGuru.Api.LiveSessions;

public sealed record ScheduleLiveSessionRequest(
    string Title,
    string? Description,
    DateTimeOffset ScheduledStartAtUtc,
    DateTimeOffset ScheduledEndAtUtc);

public sealed record UpdateLiveSessionRequest(
    string? Title,
    string? Description,
    DateTimeOffset? ScheduledStartAtUtc,
    DateTimeOffset? ScheduledEndAtUtc,
    string? Reason);

public sealed record CancelLiveSessionRequest(string Reason);

public sealed record SetParticipantScreenShareRequest(bool CanScreenShare);

public sealed record MuteParticipantTrackRequest(
    string? TrackSid,
    string? Source,
    bool Muted = true);

public sealed record RemoveParticipantRequest(string? Reason);

public sealed record LiveSessionResponse(
    Guid Id,
    Guid BatchId,
    string Title,
    string Description,
    DateTimeOffset ScheduledStartAtUtc,
    DateTimeOffset ScheduledEndAtUtc,
    string Status,
    DateTimeOffset? ActualStartAtUtc,
    DateTimeOffset? ActualEndAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReason,
    bool CanJoinNow,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record JoinLiveSessionResponse(
    string ProviderName,
    string Url,
    string Token,
    DateTimeOffset ExpiresAtUtc,
    string RoomName,
    Guid SessionId,
    string Role,
    string ParticipantIdentity,
    IReadOnlyList<string> CanPublishSources);

public sealed record LiveAttendanceIntervalDto(
    Guid Id,
    DateTimeOffset JoinedAtUtc,
    DateTimeOffset? LeftAtUtc,
    int DurationSeconds,
    string? ClosedReason,
    bool IsReconciled);

public sealed record StudentLiveAttendanceSummaryDto(
    Guid StudentId,
    string StudentName,
    int TotalAttendedSeconds,
    IReadOnlyList<LiveAttendanceIntervalDto> Intervals);

public sealed record LiveSessionParticipantStateResponse(
    Guid SessionId,
    Guid StudentId,
    bool CanScreenShare,
    bool IsRemoved,
    DateTimeOffset UpdatedAtUtc);

public sealed record LiveSessionPagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
