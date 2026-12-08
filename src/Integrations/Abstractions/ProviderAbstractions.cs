namespace URGuru.Integrations.Abstractions;

public interface IPaymentGateway
{
    string ProviderName { get; }
    bool IsConfigured { get; }
    bool IsSandbox { get; }
    string? UnconfiguredReason { get; }

    PaymentInitiationResult CreateHostedCheckoutSession(PaymentInitiationRequest request);
    PaymentWebhookVerificationResult VerifyAndParseNotification(IReadOnlyDictionary<string, string> formFields);
}

public sealed record PaymentInitiationRequest(
    string OrderId,
    decimal Amount,
    string Currency,
    string ItemTitle,
    string CustomerFirstName,
    string CustomerLastName,
    string CustomerEmail,
    string CustomerPhone,
    string CustomerAddress,
    string CustomerCity,
    string CustomerCountry,
    string? CustomField1 = null,
    string? CustomField2 = null);

public sealed record PaymentInitiationResult(
    bool Succeeded,
    string? Error,
    string? CheckoutUrl,
    bool IsSandbox,
    IReadOnlyDictionary<string, string>? FormFields);

public enum PaymentNotificationOutcome
{
    Success = 2,
    Pending = 0,
    Cancelled = -1,
    Failed = -2,
    Chargedback = -3
}

public sealed record PaymentNotificationPayload(
    string MerchantId,
    string OrderId,
    string ProviderPaymentId,
    decimal Amount,
    string AmountRaw,
    string Currency,
    int StatusCode,
    PaymentNotificationOutcome Outcome,
    string? Method,
    string? StatusMessage,
    string? CustomField1,
    string? CustomField2,
    string ProviderEventKey);

public sealed record PaymentWebhookVerificationResult(
    bool IsAuthentic,
    string? Error,
    PaymentNotificationPayload? Payload);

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
    TimeSpan? TtlOverride = null,
    string? ParticipantName = null);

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
    async Task DeleteRequiredAsync(string storageKey, CancellationToken cancellationToken)
    {
        await DeleteAsync(storageKey, cancellationToken);
        if (await ExistsAsync(storageKey, cancellationToken))
            throw new IOException("The file could not be deleted.");
    }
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
