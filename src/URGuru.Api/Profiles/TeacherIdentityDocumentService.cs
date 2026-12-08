using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.ObjectStorage;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Profiles;

public sealed class TeacherIdentityDocumentService
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".jpg", ".jpeg", ".png"
    };

    private static readonly Dictionary<string, string> NormalizedDocumentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["NIC_Front"] = "NIC_Front",
        ["NIC_Back"] = "NIC_Back",
        ["Degree_Cert"] = "Degree_Cert",
        ["QualificationCertificate"] = "Degree_Cert",
        ["NIC"] = "NIC"
    };

    private readonly URGuruDbContext _db;
    private readonly IPrivateStorageProvider _storageProvider;
    private readonly PrivateStorageOptions _storageOptions;
    private readonly IClock _clock;
    private readonly ILogger<TeacherIdentityDocumentService> _logger;

    public TeacherIdentityDocumentService(
        URGuruDbContext db,
        IPrivateStorageProvider storageProvider,
        IOptions<PrivateStorageOptions> storageOptions,
        IClock clock,
        ILogger<TeacherIdentityDocumentService> logger)
    {
        _db = db;
        _storageProvider = storageProvider;
        _storageOptions = storageOptions.Value;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IResult> UploadIdentityDocumentAsync(
        ClaimsPrincipal user,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // 1. Authenticate user identity from claims
        var userIdClaim = user.FindFirstValue("sub");
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Invalid or missing token user identifier.");
        }

        // 2. Resolve teacher profile
        var teacherProfile = await _db.TeacherProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

        if (teacherProfile is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Not Found",
                detail: "Teacher profile not found.");
        }

        // 3. Storage availability guard
        if (!_storageProvider.IsAvailable)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Service Unavailable",
                detail: "Private storage provider is currently unavailable.");
        }

        // 4. Content-Type guard: multipart/form-data
        if (!httpContext.Request.HasFormContentType)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status415UnsupportedMediaType,
                title: "Unsupported Media Type",
                detail: "Request must be multipart/form-data.");
        }

        IFormCollection form;
        try
        {
            form = await httpContext.Request.ReadFormAsync(cancellationToken);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "Payload Too Large",
                detail: "Request size exceeds the permitted limit.");
        }

        // 5. Whitelist form field keys
        foreach (var key in form.Keys)
        {
            if (!string.Equals(key, "documentType", StringComparison.OrdinalIgnoreCase))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Bad Request",
                    detail: $"Unsupported form field '{key}'. Only 'documentType' and 'file' are accepted.");
            }
        }

        // 6. Validate files presence and count
        if (form.Files.Count == 0)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "A document file is required.");
        }

        if (form.Files.Count > 1)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Only a single file can be uploaded per request.");
        }

        var file = form.Files[0];
        if (!string.Equals(file.Name, "file", StringComparison.OrdinalIgnoreCase))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: $"Expected file field named 'file', but received '{file.Name}'.");
        }

        // 7. Validate documentType
        var rawDocType = form["documentType"].ToString()?.Trim();
        if (string.IsNullOrWhiteSpace(rawDocType))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "documentType is required.");
        }

        if (!NormalizedDocumentTypes.TryGetValue(rawDocType, out var normalizedDocumentType))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: $"Unsupported documentType '{rawDocType}'. Permitted types: NIC_Front, NIC_Back, Degree_Cert, NIC.");
        }

        // 8. Validate file size
        if (file.Length == 0)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "Uploaded file is empty.");
        }

        var maxSizeBytes = _storageOptions.MaxFileSizeBytes;
        if (file.Length > maxSizeBytes)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "Payload Too Large",
                detail: $"Uploaded file exceeds the maximum allowed limit of {maxSizeBytes} bytes.");
        }

        // 9. Validate extension
        var rawExtension = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(rawExtension))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status415UnsupportedMediaType,
                title: "Unsupported Media Type",
                detail: "File must have an extension (.pdf, .jpg, .jpeg, .png).");
        }

        var extension = rawExtension.ToLowerInvariant();
        if (!AllowedExtensions.Contains(extension))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status415UnsupportedMediaType,
                title: "Unsupported Media Type",
                detail: $"File extension '{extension}' is not supported. Permitted extensions: .pdf, .jpg, .jpeg, .png.");
        }

        // 10. Validate declared Content-Type against extension
        var declaredContentType = file.ContentType?.ToLowerInvariant() ?? string.Empty;
        var isContentTypeValid = extension switch
        {
            ".pdf" => declaredContentType == "application/pdf",
            ".jpg" or ".jpeg" => declaredContentType is "image/jpeg" or "image/jpg" or "image/pjpeg",
            ".png" => declaredContentType is "image/png" or "image/x-png",
            _ => false
        };

        if (!isContentTypeValid)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status415UnsupportedMediaType,
                title: "Unsupported Media Type",
                detail: $"Declared Content-Type '{file.ContentType}' does not match allowed types for extension '{extension}'.");
        }

        var trustedContentType = extension switch
        {
            ".pdf" => "application/pdf",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            _ => declaredContentType
        };

        // 11. Validate magic bytes / file signature
        await using var fileStream = file.OpenReadStream();
        var header = new byte[16];
        var bytesRead = await fileStream.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);

        if (!MatchesFileSignature(header, bytesRead, extension))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                detail: "File content signature does not match the declared format.");
        }

        if (fileStream.CanSeek)
        {
            fileStream.Position = 0;
        }

        // 12. Save file to private storage with bounded stream
        var storageKey = $"teachers/{teacherProfile.Id:N}/docs/{Guid.NewGuid():N}{extension}";
        long actualBytesWritten;
        try
        {
            await using var boundedStream = new BoundedReadStream(fileStream, maxSizeBytes);
            actualBytesWritten = await _storageProvider.SaveAsync(
                boundedStream,
                storageKey,
                extension,
                trustedContentType,
                cancellationToken);
        }
        catch (PayloadTooLargeException)
        {
            await CleanupStorageKeyAsync(storageKey);
            return Results.Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "Payload Too Large",
                detail: $"Stream exceeded the maximum permitted size of {maxSizeBytes} bytes.");
        }
        catch (OperationCanceledException)
        {
            await CleanupStorageKeyAsync(storageKey);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save teacher document to storage.");
            await CleanupStorageKeyAsync(storageKey);
            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Service Unavailable",
                detail: "Private storage provider failed to store document.");
        }

        // 13. Persist document record in database
        var document = new TeacherIdentityDocument
        {
            Id = Guid.NewGuid(),
            TeacherProfileId = teacherProfile.Id,
            DocumentType = normalizedDocumentType,
            SecureStorageKey = storageKey,
            ContentType = trustedContentType,
            FileSizeBytes = actualBytesWritten,
            UploadedAtUtc = _clock.UtcNow
        };

        _db.TeacherIdentityDocuments.Add(document);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception dbEx)
        {
            _logger.LogError(dbEx, "Database persistence failed after storing document. Cleaning up storage object.");
            await CleanupStorageKeyAsync(storageKey);
            throw;
        }

        var response = new TeacherIdentityDocumentResponse(
            document.Id,
            document.DocumentType,
            document.ContentType,
            document.FileSizeBytes,
            document.UploadedAtUtc);

        return Results.Json(response, statusCode: StatusCodes.Status201Created);
    }

    private static bool MatchesFileSignature(byte[] header, int bytesRead, string extension)
    {
        return extension switch
        {
            // PDF: %PDF- (0x25, 0x50, 0x44, 0x46, 0x2D)
            ".pdf" => bytesRead >= 5 &&
                      header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46 && header[4] == 0x2D,

            // JPEG: 0xFF, 0xD8, 0xFF
            ".jpg" or ".jpeg" => bytesRead >= 3 &&
                                 header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,

            // PNG: 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A
            ".png" => bytesRead >= 8 &&
                      header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                      header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,

            _ => false
        };
    }

    private async Task CleanupStorageKeyAsync(string storageKey)
    {
        try
        {
            await _storageProvider.DeleteAsync(storageKey, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to clean up storage key {StorageKey} after aborted/failed operation. Orphan reconciliation required.", storageKey);
        }
    }

    private sealed class PayloadTooLargeException(string message) : Exception(message);

    private sealed class BoundedReadStream : Stream
    {
        private readonly Stream _inner;
        private readonly long _maxBytes;
        private long _totalRead;

        public BoundedReadStream(Stream inner, long maxBytes)
        {
            _inner = inner;
            _maxBytes = maxBytes;
        }

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;
        public override long Position
        {
            get => _inner.Position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = _inner.Read(buffer, offset, count);
            _totalRead += read;
            if (_totalRead > _maxBytes)
            {
                throw new PayloadTooLargeException($"Stream exceeded maximum allowed size of {_maxBytes} bytes.");
            }
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await _inner.ReadAsync(buffer, cancellationToken);
            _totalRead += read;
            if (_totalRead > _maxBytes)
            {
                throw new PayloadTooLargeException($"Stream exceeded maximum allowed size of {_maxBytes} bytes.");
            }
            return read;
        }

        public override void Flush() => _inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
