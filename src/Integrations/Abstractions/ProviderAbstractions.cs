namespace URGuru.Integrations.Abstractions;

public interface IPaymentGateway
{
    // Bound during payment provider selection (manual refunds, webhook reconciliation).
}

public interface ILiveVideoProvider
{
    // Bound during live video provider selection (no automatic recording).
}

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
