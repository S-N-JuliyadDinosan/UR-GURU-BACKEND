namespace URGuru.Integrations.Abstractions;

public interface IPaymentGateway
{
    // Bound during payment provider selection (manual refunds, webhook reconciliation).
}

public interface ILiveVideoProvider
{
    bool IsAvailable { get; }
    string ClientUrl { get; }
    LiveJoinTokenResult CreateJoinToken(LiveJoinTokenRequest request);
    Task EnsureRoomAsync(string roomName, TimeSpan? emptyTimeout = null, CancellationToken cancellationToken = default);
    Task DeleteRoomAsync(string roomName, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LiveRoomParticipant>> ListParticipantsAsync(string roomName, CancellationToken cancellationToken = default);
    Task UpdateParticipantPermissionsAsync(
        string roomName,
        string participantIdentity,
        bool canPublish,
        bool canSubscribe,
        IReadOnlyCollection<string> canPublishSources,
        CancellationToken cancellationToken = default);
    Task MutePublishedTrackAsync(
        string roomName,
        string participantIdentity,
        string trackSid,
        bool muted,
        CancellationToken cancellationToken = default);
    Task RemoveParticipantAsync(
        string roomName,
        string participantIdentity,
        CancellationToken cancellationToken = default);
    LiveWebhookVerificationResult VerifyAndParseWebhook(string rawBody, string? authorizationHeader);
}

public sealed record LiveJoinTokenRequest(
    string RoomName,
    string ParticipantIdentity,
    string ParticipantRoleLabel,
    bool CanPublish,
    bool CanSubscribe,
    IReadOnlyCollection<string> CanPublishSources,
    TimeSpan? TtlOverride = null);

public sealed record LiveJoinTokenResult(
    string Token,
    DateTimeOffset ExpiresAtUtc);

public sealed record LiveRoomTrack(
    string Sid,
    string Type,
    string Source,
    bool Muted);

public sealed record LiveRoomParticipant(
    string Sid,
    string Identity,
    IReadOnlyList<LiveRoomTrack> Tracks);

public sealed record LiveWebhookEventPayload(
    string EventId,
    string EventType,
    DateTimeOffset? CreatedAtUtc,
    string? RoomSid,
    string? RoomName,
    string? ParticipantSid,
    string? ParticipantIdentity);

public sealed record LiveWebhookVerificationResult(
    bool IsValid,
    string? Error,
    LiveWebhookEventPayload? Payload);

public interface IPrivateStorageProvider
{
    bool IsAvailable { get; }
    Task<long> SaveAsync(Stream stream, string storageKey, string extension, string contentType, CancellationToken cancellationToken);
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken);
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken);
    Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken);
}

public interface IEmailNotificationSender
{
    bool IsAvailable { get; }
    Task SendVerificationAsync(string email, string token, CancellationToken cancellationToken);
    Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken);
    Task SendTeacherInterviewAsync(string email, DateTimeOffset scheduledAtUtc, string meetLink,
        CancellationToken cancellationToken);
    Task SendTeacherFinalDecisionAsync(string email, string decision, string reason,
        CancellationToken cancellationToken);
}
