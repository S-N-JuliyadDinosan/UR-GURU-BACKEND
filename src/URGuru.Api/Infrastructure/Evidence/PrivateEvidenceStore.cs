using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace URGuru.Api.Infrastructure.Evidence;

public sealed class PrivateEvidenceStore(IConfiguration configuration, IDataProtectionProvider protection)
{
    private const int MaxBytes = 10 * 1024 * 1024;
    private readonly IDataProtector _protector = protection.CreateProtector("URGuru.PrivateEvidence.v1");
    private readonly string _root = configuration["PrivateEvidence:Root"] ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "URGuru", "Evidence");

    public UploadAuthorization Authorize(Guid ownerUserId, string purpose)
    {
        var ticket = new UploadTicket(Guid.NewGuid(), ownerUserId, purpose, DateTime.UtcNow.AddMinutes(15));
        var protectedTicket = _protector.Protect(JsonSerializer.Serialize(ticket));
        return new UploadAuthorization(ticket.UploadId, $"/api/v1/private-uploads/{ticket.UploadId}",
            protectedTicket, ticket.ExpiresAt);
    }

    public async Task<bool> StoreAsync(Guid uploadId, Guid ownerUserId, string purpose, string? protectedTicket,
        string? contentType, Stream body, CancellationToken cancellationToken)
    {
        if (!TryTicket(uploadId, ownerUserId, purpose, protectedTicket) ||
            contentType is not ("application/pdf" or "image/jpeg" or "image/png")) return false;
        await using var content = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (content.Length + read > MaxBytes) return false;
            await content.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        if (content.Length == 0) return false;
        var record = new EvidenceRecord(uploadId, ownerUserId, purpose, contentType,
            Convert.ToBase64String(content.ToArray()), DateTime.UtcNow);
        var protectedBytes = _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(record));
        Directory.CreateDirectory(_root);
        try
        {
            await using var file = new FileStream(PathFor(uploadId), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await file.WriteAsync(protectedBytes, cancellationToken);
            return true;
        }
        catch (IOException) { return false; }
    }

    public async Task<EvidenceRecord?> ReadAsync(Guid uploadId, CancellationToken cancellationToken)
    {
        var path = PathFor(uploadId);
        if (!File.Exists(path)) return null;
        try
        {
            var encrypted = await File.ReadAllBytesAsync(path, cancellationToken);
            return JsonSerializer.Deserialize<EvidenceRecord>(_protector.Unprotect(encrypted));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException)
        {
            return null;
        }
    }

    public async Task<bool> OwnsAsync(Guid uploadId, Guid ownerUserId, string purpose,
        CancellationToken cancellationToken)
    {
        var record = await ReadAsync(uploadId, cancellationToken);
        return record is not null && record.OwnerUserId == ownerUserId && record.Purpose == purpose;
    }

    private bool TryTicket(Guid uploadId, Guid ownerUserId, string purpose, string? protectedTicket)
    {
        if (string.IsNullOrWhiteSpace(protectedTicket)) return false;
        try
        {
            var ticket = JsonSerializer.Deserialize<UploadTicket>(_protector.Unprotect(protectedTicket));
            return ticket is not null && ticket.UploadId == uploadId && ticket.OwnerUserId == ownerUserId &&
                ticket.Purpose == purpose && ticket.ExpiresAt > DateTime.UtcNow;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException) { return false; }
    }

    private string PathFor(Guid uploadId) => Path.Combine(_root, uploadId.ToString("N") + ".evidence");

    private sealed record UploadTicket(Guid UploadId, Guid OwnerUserId, string Purpose, DateTime ExpiresAt);
    public sealed record UploadAuthorization(Guid UploadId, string UploadUrl, string UploadTicket, DateTime ExpiresAt);
    public sealed record EvidenceRecord(Guid UploadId, Guid OwnerUserId, string Purpose,
        string ContentType, string DataBase64, DateTime UploadedAt);
}
