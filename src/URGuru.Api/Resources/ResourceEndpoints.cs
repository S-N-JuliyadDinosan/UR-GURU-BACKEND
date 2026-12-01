using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.Extensions;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LearningResources.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Resources;

public sealed record MaterialDto(Guid Id, Guid ClassId, Guid? BatchId, string Title,
    string Description, string FileName, long FileSizeBytes, string Status, DateTimeOffset CreatedAtUtc);
public sealed record MaterialStatusRequest(string Status);
public sealed record MaterialDownloadResponse(string Url, DateTimeOffset ExpiresAtUtc);

public static class ResourceEndpoints
{
    private static readonly object StatusTransitionLock = new();
    public const int MaxFileSizeBytes = 20 * 1024 * 1024;
    public static IEndpointRouteBuilder MapResourceEndpoints(this IEndpointRouteBuilder app)
    {
        var teacher = app.MapGroup("/api/v1/teacher").WithTags("Resources")
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher);
        teacher.MapPost("/classes/{classId:guid}/materials", Upload)
            .Accepts<Stream>("application/pdf").Produces<MaterialDto>(201)
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxFileSizeBytes));
        teacher.MapPatch("/materials/{materialId:guid}/status", ChangeStatus);
        var read = app.MapGroup("/api/v1").WithTags("Resources").RequireAuthorization();
        read.MapGet("/classes/{classId:guid}/materials", List);
        read.MapGet("/materials/{materialId:guid}/download", Download);
        read.MapGet("/materials/{materialId:guid}/file", File).ExcludeFromDescription();
        return app;
    }

    private static Guid UserId(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue("sub"), out var id) ? id : Guid.Empty;
    private static MaterialDto Dto(LearningMaterial m) => new(m.Id, m.ClassOfferingId, m.BatchId,
        m.Title, m.Description, m.OriginalFileName, m.FileSizeBytes, m.Status.ToString(), m.CreatedAtUtc);
    private static Task<bool> Owns(Guid classId, ClaimsPrincipal user, URGuruDbContext db, CancellationToken ct) =>
        db.ClassOfferings.AnyAsync(c => c.Id == classId && db.TeacherProfiles.Any(t =>
            t.Id == c.TeacherProfileId && t.UserId == UserId(user) && t.VerificationStatus == VerificationStatus.Approved), ct);

    private static IQueryable<Enrollment> Entitlements(Guid classId, ClaimsPrincipal user,
        URGuruDbContext db, DateTimeOffset now) => db.Enrollments.Where(e =>
            e.Batch.ClassOfferingId == classId && e.Batch.Status != BatchStatus.Cancelled &&
            e.Status == EnrollmentStatus.Active && e.AccessStartsAtUtc <= now &&
            (e.AccessEndsAtUtc == null || e.AccessEndsAtUtc > now) &&
            db.StudentProfiles.Any(s => s.Id == e.StudentId && s.UserId == UserId(user)));

    private static async Task<bool> CanRead(LearningMaterial m, ClaimsPrincipal user, URGuruDbContext db,
        TimeProvider clock, CancellationToken ct) => m.Status == LearningMaterialStatus.Active &&
        await db.ClassOfferings.AnyAsync(c => c.Id == m.ClassOfferingId && c.Status != ClassStatus.Archived, ct) &&
        (await Owns(m.ClassOfferingId, user, db, ct) ||
         await Entitlements(m.ClassOfferingId, user, db, clock.GetUtcNow())
             .AnyAsync(e => m.BatchId == null || e.BatchId == m.BatchId, ct));

    private static async Task<IResult> Upload(Guid classId, string title, string fileName,
        HttpContext http, URGuruDbContext db, IPrivateStorageProvider storage, TimeProvider clock,
        CancellationToken ct, Guid? batchId = null, string? description = null)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!await Owns(classId, http.User, db, ct) ||
            !await db.ClassOfferings.AnyAsync(c => c.Id == classId && c.Status != ClassStatus.Archived, ct))
            return Results.NotFound();
        if (batchId.HasValue && !await db.ClassBatches.AnyAsync(b => b.Id == batchId &&
            b.ClassOfferingId == classId && b.Status != BatchStatus.Cancelled, ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200 || description?.Length > 1000 ||
            string.IsNullOrWhiteSpace(fileName) || fileName.Length > 255 || fileName.Contains('/') ||
            fileName.Contains('\\') || fileName.Any(char.IsControl) ||
            !fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(http.Request.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase))
            return Results.Problem(statusCode: 400, title: "Invalid PDF metadata");
        if (http.Request.ContentLength > MaxFileSizeBytes) return Results.StatusCode(413);
        if (!storage.IsAvailable) return Results.Problem(statusCode: 503, title: "Private storage unavailable");
        // Bounded streaming into private storage:
        // Reads initial header into small buffer for %PDF- signature validation,
        // then streams remaining payload into IPrivateStorageProvider via bounded CountingPassThroughStream.
        var header = new byte[8];
        var headerRead = 0;
        while (headerRead < header.Length)
        {
            var read = await http.Request.Body.ReadAsync(header.AsMemory(headerRead, header.Length - headerRead), ct);
            if (read == 0) break;
            headerRead += read;
        }

        if (headerRead < 5 || !header.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
            return Results.Problem(statusCode: 400, title: "Invalid PDF signature");

        var teacherId = await db.TeacherProfiles.Where(t => t.UserId == UserId(http.User))
            .Select(t => t.Id).SingleAsync(ct);
        var material = new LearningMaterial { Id = Guid.NewGuid(), ClassOfferingId = classId,
            BatchId = batchId, UploadedByTeacherId = teacherId, Title = title.Trim(),
            Description = description?.Trim() ?? "", OriginalFileName = fileName,
            CreatedAtUtc = clock.GetUtcNow() };
        material.SecureStorageKey = $"materials/{material.Id:N}/{Guid.NewGuid():N}.pdf";

        long totalStoredBytes;
        await using (var passThrough = new CountingPassThroughStream(header, headerRead, http.Request.Body, MaxFileSizeBytes))
        {
            try
            {
                totalStoredBytes = await storage.SaveAsync(passThrough, material.SecureStorageKey, ".pdf", "application/pdf", ct);
            }
            catch (PayloadTooLargeException)
            {
                await storage.DeleteAsync(material.SecureStorageKey, CancellationToken.None);
                return Results.StatusCode(413);
            }
            catch (IOException)
            {
                await storage.DeleteAsync(material.SecureStorageKey, CancellationToken.None);
                return Results.Problem(statusCode: 503, title: "Private storage unavailable");
            }
            catch (UnauthorizedAccessException)
            {
                await storage.DeleteAsync(material.SecureStorageKey, CancellationToken.None);
                return Results.Problem(statusCode: 503, title: "Private storage unavailable");
            }
            catch
            {
                await storage.DeleteAsync(material.SecureStorageKey, CancellationToken.None);
                throw;
            }
        }

        material.FileSizeBytes = totalStoredBytes;
        try
        {
            db.LearningMaterials.Add(material);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await storage.DeleteAsync(material.SecureStorageKey, CancellationToken.None);
            throw;
        }
        return Results.Created($"/api/v1/materials/{material.Id}/download", Dto(material));
    }

    private static async Task<IResult> List(Guid classId, HttpContext http, URGuruDbContext db,
        TimeProvider clock, CancellationToken ct, int skip = 0, int take = 50)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (skip < 0 || take is < 1 or > 100) return Results.BadRequest();
        if (!await db.ClassOfferings.AnyAsync(c => c.Id == classId && c.Status != ClassStatus.Archived, ct))
            return Results.NotFound();
        var owner = await Owns(classId, http.User, db, ct);
        var entitlements = Entitlements(classId, http.User, db, clock.GetUtcNow());
        if (!owner && !await entitlements.AnyAsync(ct)) return Results.NotFound();
        var rows = await db.LearningMaterials.AsNoTracking().Where(m => m.ClassOfferingId == classId &&
            m.Status == LearningMaterialStatus.Active && (owner || m.BatchId == null ||
                entitlements.Any(e => e.BatchId == m.BatchId)))
            .OrderByDescending(m => m.CreatedAtUtc).ThenBy(m => m.Id).Skip(skip).Take(take).ToListAsync(ct);
        return Results.Ok(rows.Select(Dto));
    }

    private static async Task<IResult> Download(Guid materialId, HttpContext http, URGuruDbContext db,
        IDataProtectionProvider protection, TimeProvider clock, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        var m = await db.LearningMaterials.AsNoTracking().SingleOrDefaultAsync(m => m.Id == materialId, ct);
        if (m is null || !await CanRead(m, http.User, db, clock, ct)) return Results.NotFound();
        var expiry = clock.GetUtcNow().AddMinutes(5);
        var token = protection.CreateProtector("material-download-v1")
            .Protect($"{materialId:N}:{UserId(http.User):N}:{expiry.ToUnixTimeSeconds()}");
        return Results.Ok(new MaterialDownloadResponse($"/api/v1/materials/{materialId}/file?token={Uri.EscapeDataString(token)}", expiry));
    }

    private static async Task<IResult> File(Guid materialId, string token, HttpContext http,
        URGuruDbContext db, IDataProtectionProvider protection, IPrivateStorageProvider storage,
        TimeProvider clock, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        try
        {
            var parts = protection.CreateProtector("material-download-v1").Unprotect(token).Split(':');
            if (parts.Length != 3 || parts[0] != materialId.ToString("N") || parts[1] != UserId(http.User).ToString("N") ||
                !long.TryParse(parts[2], out var expiry) || expiry <= clock.GetUtcNow().ToUnixTimeSeconds())
                return Results.NotFound();
        }
        catch (CryptographicException) { return Results.NotFound(); }
        var m = await db.LearningMaterials.AsNoTracking().SingleOrDefaultAsync(m => m.Id == materialId, ct);
        if (m is null || !await CanRead(m, http.User, db, clock, ct)) return Results.NotFound();
        if (!storage.IsAvailable) return Results.Problem(statusCode: 503);
        try
        {
            var stream = await storage.OpenReadAsync(m.SecureStorageKey, ct);
            return stream is null ? Results.NotFound() : Results.File(stream, "application/pdf", m.OriginalFileName);
        }
        catch (IOException) { return Results.Problem(statusCode: 503); }
        catch (UnauthorizedAccessException) { return Results.Problem(statusCode: 503); }
    }

    private static async Task<IResult> ChangeStatus(Guid materialId, MaterialStatusRequest request,
        HttpContext http, URGuruDbContext db, TimeProvider clock, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (request.Status is not ("Archived" or "Withdrawn")) return Results.BadRequest();
        var targetStatus = Enum.Parse<LearningMaterialStatus>(request.Status);
        var now = clock.GetUtcNow();

        // Check material existence and ownership first
        var m = await db.LearningMaterials.AsNoTracking().SingleOrDefaultAsync(m => m.Id == materialId, ct);
        if (m is null || !await Owns(m.ClassOfferingId, http.User, db, ct)) return Results.NotFound();

        // Concurrency-safe atomic transition from Active to targetStatus
        if (db.Database.IsRelational())
        {
            // If already in target status, idempotent 204
            if (m.Status == targetStatus) return Results.NoContent();
            // If already in another terminal status, 409 Conflict
            if (m.Status != LearningMaterialStatus.Active) return Results.Conflict();

            var rows = await db.LearningMaterials
                .Where(x => x.Id == materialId && x.Status == LearningMaterialStatus.Active)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, targetStatus)
                    .SetProperty(x => x.WithdrawnAtUtc, now), ct);

            if (rows == 0)
            {
                // Another request mutated status concurrently: recheck current state
                var current = await db.LearningMaterials.AsNoTracking().SingleOrDefaultAsync(x => x.Id == materialId, ct);
                if (current is not null && current.Status == targetStatus)
                    return Results.NoContent();
                return Results.Conflict();
            }
        }
        else
        {
            // In-Memory test host fallback with lock and state re-verification to simulate atomic DB update
            lock (StatusTransitionLock)
            {
                var tracked = db.LearningMaterials.SingleOrDefault(x => x.Id == materialId);
                if (tracked is null) return Results.NotFound();
                if (tracked.Status == targetStatus) return Results.NoContent();
                if (tracked.Status != LearningMaterialStatus.Active) return Results.Conflict();

                tracked.Status = targetStatus;
                tracked.WithdrawnAtUtc = now;
                db.SaveChanges();
            }
        }

        return Results.NoContent();
    }

    private sealed class PayloadTooLargeException : Exception { }

    private sealed class CountingPassThroughStream : Stream
    {
        private readonly byte[] _initialBuffer;
        private readonly int _initialBufferLength;
        private int _initialBufferOffset;
        private readonly Stream _innerStream;
        private readonly long _maxAllowedBytes;
        private long _totalReadBytes;

        public CountingPassThroughStream(byte[] initialBuffer, int initialBufferLength, Stream innerStream, long maxAllowedBytes)
        {
            _initialBuffer = initialBuffer;
            _initialBufferLength = initialBufferLength;
            _initialBufferOffset = 0;
            _innerStream = innerStream;
            _maxAllowedBytes = maxAllowedBytes;
            _totalReadBytes = 0;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => _totalReadBytes;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).GetAwaiter().GetResult();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (buffer.Length == 0) return 0;

            // 1. First drain whatever was pre-read into the initial buffer
            if (_initialBufferOffset < _initialBufferLength)
            {
                var available = _initialBufferLength - _initialBufferOffset;
                var toCopy = Math.Min(available, buffer.Length);
                _initialBuffer.AsSpan(_initialBufferOffset, toCopy).CopyTo(buffer.Span);
                _initialBufferOffset += toCopy;
                _totalReadBytes += toCopy;
                if (_totalReadBytes > _maxAllowedBytes)
                    throw new PayloadTooLargeException();
                return toCopy;
            }

            // 2. Read directly from the underlying request stream
            var read = await _innerStream.ReadAsync(buffer, cancellationToken);
            if (read > 0)
            {
                _totalReadBytes += read;
                if (_totalReadBytes > _maxAllowedBytes)
                    throw new PayloadTooLargeException();
            }

            return read;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
