using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using URGuru.Integrations.Abstractions;

namespace URGuru.Integrations.ObjectStorage;

public sealed class LocalPrivateStorageProvider : IPrivateStorageProvider
{
    private readonly string _rootPath;
    private readonly string _normalizedRootWithTrailingSep;
    private readonly ILogger<LocalPrivateStorageProvider> _logger;

    public LocalPrivateStorageProvider(
        IOptions<PrivateStorageOptions> options,
        ILogger<LocalPrivateStorageProvider> logger,
        string? customRootDirectory = null)
    {
        _logger = logger;
        var configuredPath = options.Value.LocalStoragePath;
        var baseDir = customRootDirectory ?? AppContext.BaseDirectory;
        _rootPath = Path.IsPathRooted(configuredPath)
            ? Path.GetFullPath(configuredPath)
            : Path.GetFullPath(Path.Combine(baseDir, configuredPath));

        _normalizedRootWithTrailingSep = _rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                         + Path.DirectorySeparatorChar;

        // Ensure root storage directory exists
        Directory.CreateDirectory(_rootPath);
    }

    public bool IsAvailable => true;

    public async Task<long> SaveAsync(
        Stream stream,
        string storageKey,
        string extension,
        string contentType,
        CancellationToken cancellationToken)
    {
        var fullPath = ResolveSafePath(storageKey);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (File.Exists(fullPath)) throw new StorageObjectAlreadyExistsException();
        var stagingPath = fullPath + ".upload-" + Guid.NewGuid().ToString("N");
        try
        {
            long length;
            await using (var fileStream = new FileStream(stagingPath, FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await stream.CopyToAsync(fileStream, cancellationToken);
                await fileStream.FlushAsync(cancellationToken);
                length = fileStream.Length;
            }
            cancellationToken.ThrowIfCancellationRequested();
            try { File.Move(stagingPath, fullPath, overwrite: false); }
            catch (IOException) when (File.Exists(fullPath)) { throw new StorageObjectAlreadyExistsException(); }
            return length;
        }
        finally
        {
            if (File.Exists(stagingPath)) File.Delete(stagingPath);
        }
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        try { return DeleteRequiredAsync(storageKey, cancellationToken); }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete storage key {StorageKey}", storageKey);
            return Task.CompletedTask;
        }
    }

    public Task DeleteRequiredAsync(string storageKey, CancellationToken cancellationToken)
    {
        try
        {
            var fullPath = ResolveSafePath(storageKey);
            File.Delete(fullPath);
        }
        catch (DirectoryNotFoundException)
        {
            // The file is already absent.
        }
        return Task.CompletedTask;
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        var fullPath = ResolveSafePath(storageKey);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream fileStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult<Stream?>(fileStream);
    }

    public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken)
    {
        var fullPath = ResolveSafePath(storageKey);
        return Task.FromResult(File.Exists(fullPath));
    }

    private string ResolveSafePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
        {
            throw new ArgumentException("Storage key cannot be null or whitespace.", nameof(storageKey));
        }

        var relativePath = storageKey.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, relativePath));

        if (!fullPath.StartsWith(_normalizedRootWithTrailingSep, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Path traversal detected for storage key '{storageKey}'.");
        }

        return fullPath;
    }
}
