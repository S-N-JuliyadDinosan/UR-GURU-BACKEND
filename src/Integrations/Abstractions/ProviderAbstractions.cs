namespace URGuru.Integrations.Abstractions;

/// <summary>
/// Payment gateway port. The production provider (e.g. PayHere) is not procured yet (ADR-002);
/// Development binds a signed sandbox. Refunds and payouts stay manual — no money moves through this port.
/// </summary>
public interface IPaymentGateway
{
    bool IsAvailable { get; }
    string ProviderName { get; }

    /// <summary>Starts a hosted checkout for a server-verified amount. Never trust client amounts.</summary>
    Task<PaymentInitiation> InitiateAsync(PaymentInitiationRequest request, CancellationToken cancellationToken);

    /// <summary>Authenticates a raw webhook body against the provider signature. Must be constant-time.</summary>
    bool VerifyWebhookSignature(string rawBody, string? signature);

    /// <summary>Parses an already-authenticated webhook body; null when the payload is malformed.</summary>
    PaymentWebhookEvent? ParseWebhook(string rawBody);
}

public sealed record PaymentInitiationRequest(Guid OrderId, Guid PaymentId, decimal Amount, string CurrencyCode,
    string Description);

public sealed record PaymentInitiation(string ProviderTransactionId, string CheckoutUrl,
    IReadOnlyDictionary<string, string> CheckoutFields);

/// <summary>Normalised gateway notification. Status is one of Completed, Failed.</summary>
public sealed record PaymentWebhookEvent(string EventId, string EventType, string ProviderTransactionId,
    decimal Amount, string CurrencyCode, string Status);

/// <summary>
/// Live classroom provider port (no automatic recording). Development binds a signed sandbox;
/// the production vendor is not selected yet (ADR-002).
/// </summary>
public interface ILiveVideoProvider
{
    bool IsAvailable { get; }
    string ProviderName { get; }

    /// <summary>Returns a provider room identifier for a scheduled session (idempotent per session).</summary>
    Task<string> EnsureRoomAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Issues a short-lived, role-specific join credential for a single participant.</summary>
    LiveJoinCredential IssueJoinCredential(string roomId, string participantId, string displayName,
        LiveParticipantRole role, DateTimeOffset expiresAtUtc);

    bool VerifyWebhookSignature(string rawBody, string? signature);
}

public enum LiveParticipantRole
{
    Host = 0,
    Attendee = 1
}

public sealed record LiveJoinCredential(string Token, string JoinUrl, DateTimeOffset ExpiresAtUtc);

/// <summary>
/// XACT question catalogue port (Exam Munnodi). UR GURU never authors questions locally.
/// Answer keys and explanations are only requested by the server for scoring/review after submission.
/// </summary>
public interface IXactQuestionSource
{
    bool IsAvailable { get; }
    string ProviderCode { get; }
    Task<IReadOnlyList<XactSourcePaper>> GetPapersAsync(string? subjectCode, int? year, string? medium,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<XactSourceTopic>> GetTopicsAsync(string? subjectCode, CancellationToken cancellationToken);
    Task<IReadOnlyList<XactSourceQuestion>> GetQuestionsAsync(XactQuestionQuery query,
        CancellationToken cancellationToken);
    /// <summary>Returns question content (no answers) for the given source ids, in any order.</summary>
    Task<IReadOnlyList<XactSourceQuestion>> GetQuestionsByIdsAsync(IReadOnlyCollection<string> questionIds,
        CancellationToken cancellationToken);
    /// <summary>Returns questions including answer keys. Server-side use only.</summary>
    Task<IReadOnlyList<XactSourceQuestionWithAnswer>> GetAnswerKeysAsync(IReadOnlyCollection<string> questionIds,
        CancellationToken cancellationToken);
    Task<XactSourceHealth> CheckHealthAsync(CancellationToken cancellationToken);
}

public sealed record XactQuestionQuery(string SubjectCode, string? Medium, string? PaperId,
    IReadOnlyCollection<string>? TopicIds, int? Year, int Limit);

public sealed record XactSourcePaper(string PaperId, string SubjectCode, int Year, string Medium, string Title,
    int QuestionCount);

public sealed record XactSourceTopic(string TopicId, string SubjectCode, string Name);

public sealed record XactSourceQuestion(string QuestionId, string SubjectCode, string? PaperId, string TopicId,
    int? Year, string Medium, string Stem, IReadOnlyList<string> Options);

public sealed record XactSourceQuestionWithAnswer(string QuestionId, int CorrectOptionIndex, string? Explanation);

public sealed record XactSourceHealth(bool Reachable, string ProviderCode, string Mode, string? Detail);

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

    /// <summary>
    /// Welcome email for an account created by an admin: contains a link to set the first password.
    /// Defaults to the password-reset email so existing implementations keep working.
    /// </summary>
    Task SendAccountInvitationAsync(string email, string fullName, string role, string token,
        CancellationToken cancellationToken) => SendPasswordResetAsync(email, token, cancellationToken);
}
