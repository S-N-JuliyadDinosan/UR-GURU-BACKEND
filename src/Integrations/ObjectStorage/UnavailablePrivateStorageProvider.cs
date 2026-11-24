using URGuru.Integrations.Abstractions;

namespace URGuru.Integrations.ObjectStorage;

public sealed class UnavailablePrivateStorageProvider : IPrivateStorageProvider
{
    public bool IsAvailable => false;

    public Task<long> SaveAsync(
        Stream stream,
        string storageKey,
        string extension,
        string contentType,
        CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("Private storage provider is unavailable or not configured for this environment.");
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        return Task.FromResult<Stream?>(null);
    }

    public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken)
    {
        return Task.FromResult(false);
    }
}
