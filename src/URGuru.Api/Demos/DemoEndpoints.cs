using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using URGuru.Api.Classes;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.ObjectStorage;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Demos;

public sealed record CreateDemoRequest(string Title, string Description, int DurationSeconds,
    string ContentType, long FileSizeBytes, bool RightsDeclared, string RightsEvidence);
public sealed record CreateDemoResponse(Guid Id, string ProcessingStatus, DateTimeOffset UploadExpiresAtUtc,
    string UploadPath);
public sealed record TeacherDemoDto(Guid Id, Guid ClassOfferingId, string Title, string Description,
    int DurationSeconds, string ProcessingStatus, string ModerationStatus, string? RejectionReason,
    DateTimeOffset? PublishedAtUtc, DateTimeOffset? ReviewedAtUtc, DateTimeOffset CreatedAtUtc);
public sealed record CompleteDemoResponse(Guid Id, string ProcessingStatus, string ModerationStatus, TeacherDemoDto Demo);
public sealed record PlaybackResponse(string Url, DateTimeOffset ExpiresAtUtc);

public static class DemoEndpoints
{
    public static IEndpointRouteBuilder MapDemoEndpoints(this IEndpointRouteBuilder app)
    {
        var teacher = app.MapGroup("/api/v1/teacher").WithTags("Demo Videos")
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher);
        teacher.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        teacher.MapPost("/classes/{classId:guid}/demos", Create)
            .Accepts<CreateDemoRequest>("application/json").Produces<CreateDemoResponse>(201)
            .ProducesProblem(400).Produces(401).Produces(403).Produces(404).ProducesProblem(503);
        teacher.MapGet("/classes/{classId:guid}/demos", ListOwn)
            .Produces<IReadOnlyList<TeacherDemoDto>>(200).Produces(401).Produces(403).Produces(404);
        teacher.MapPut("/demos/{demoId:guid}/upload", Upload)
            .Produces(204).ProducesProblem(400).Produces(401)
            .Produces(403).Produces(404).ProducesProblem(409).ProducesProblem(413)
            .ProducesProblem(503);
        teacher.MapPost("/demos/{demoId:guid}/complete-upload", Complete)
            .Produces<CompleteDemoResponse>(200).Produces(401).Produces(403).Produces(404)
            .ProducesProblem(409).ProducesProblem(503);
        app.MapGet("/api/v1/classes/{classId:guid}/demos", List)
            .WithTags("Demo Videos").AllowAnonymous().RequireRateLimiting("public-read")
            .Produces<IReadOnlyList<PublicDemoVideoDto>>(200).Produces(404);
        app.MapGet("/api/v1/demos/{demoId:guid}/playback", Playback)
            .WithTags("Demo Videos").AllowAnonymous().RequireRateLimiting("public-read")
            .Produces<PlaybackResponse>(200).Produces(404).ProducesProblem(503);
        app.MapGet("/api/v1/demos/{demoId:guid}/stream", Stream)
            .WithTags("Demo Videos").AllowAnonymous().RequireRateLimiting("public-read")
            .Produces(200).Produces(404).ProducesProblem(503).ExcludeFromDescription();
        return app;
    }

    private static async Task<Guid?> Owner(ClaimsPrincipal principal, URGuruDbContext db, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var userId)) return null;
        return await db.TeacherProfiles.Where(t => t.UserId == userId &&
            t.VerificationStatus == VerificationStatus.Approved)
            .Select(t => (Guid?)t.Id).SingleOrDefaultAsync(ct);
    }

    private static bool LocalReady(IHostEnvironment environment, IPrivateStorageProvider storage) =>
        environment.IsDevelopment() && storage.IsAvailable;

    private static async Task<IResult> Create(Guid classId, CreateDemoRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, IPrivateStorageProvider storage,
        IHostEnvironment environment, IOptions<DemoOptions> options, CancellationToken ct)
    {
        if (!LocalReady(environment, storage)) return Results.Problem(statusCode: 503, title: "Demo storage unavailable");
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 200 ||
            request.Description?.Length > 1000 || request.DurationSeconds is < 1 or > 7200 ||
            request.FileSizeBytes is < 12 || request.FileSizeBytes > o.MaxFileSizeBytes ||
            !string.Equals(request.ContentType, "video/mp4", StringComparison.OrdinalIgnoreCase) ||
            !o.AllowedContentTypes.Contains(request.ContentType, StringComparer.OrdinalIgnoreCase) ||
            !request.RightsDeclared || string.IsNullOrWhiteSpace(request.RightsEvidence) ||
            request.RightsEvidence.Length > 1000)
            return Results.Problem(statusCode: 400, title: "Invalid demo metadata or rights declaration");
        var owner = await Owner(principal, db, ct);
        if (owner is null) return Results.NotFound();
        if (!await db.ClassOfferings.AnyAsync(c => c.Id == classId &&
            c.TeacherProfileId == owner && c.Status != ClassStatus.Archived, ct)) return Results.NotFound();
        var id = Guid.NewGuid();
        var expiry = DateTimeOffset.UtcNow.AddMinutes(o.UploadExpiryMinutes);
        db.DemoVideos.Add(new DemoVideo
        {
            Id = id, TeacherProfileId = owner.Value, ClassOfferingId = classId,
            Title = request.Title.Trim(), Description = request.Description?.Trim() ?? "",
            DurationSeconds = request.DurationSeconds, ContentType = "video/mp4",
            FileSizeBytes = request.FileSizeBytes, RightsDeclared = true,
            RightsEvidence = request.RightsEvidence.Trim(), UploadExpiresAtUtc = expiry,
            SecureStorageKey = $"demos/{id:N}/{Guid.NewGuid():N}.mp4"
        });
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/teacher/demos/{id}",
            new CreateDemoResponse(id, "Uploading", expiry, $"/api/v1/teacher/demos/{id}/upload"));
    }

    private static async Task<IResult> Upload(Guid demoId, HttpContext http, ClaimsPrincipal principal,
        URGuruDbContext db, IPrivateStorageProvider storage, IHostEnvironment environment,
        IOptions<DemoOptions> options, CancellationToken ct)
    {
        if (!LocalReady(environment, storage)) return Results.Problem(statusCode: 503);
        var owner = await Owner(principal, db, ct);
        var demo = await db.DemoVideos.SingleOrDefaultAsync(d => d.Id == demoId && d.TeacherProfileId == owner, ct);
        if (demo is null) return Results.NotFound();
        if (demo.ProcessingStatus != DemoVideoProcessingStatus.Uploading || demo.UploadedAtUtc != null ||
            demo.UploadExpiresAtUtc <= DateTimeOffset.UtcNow) return Results.Problem(statusCode: 409);
        if (http.Request.ContentLength != demo.FileSizeBytes ||
            !string.Equals(http.Request.ContentType, demo.ContentType, StringComparison.OrdinalIgnoreCase))
            return Results.Problem(statusCode: 400, title: "Upload size or content type mismatch");
        var bodyLimit = http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (bodyLimit is { IsReadOnly: false })
            bodyLimit.MaxRequestBodySize = Math.Min(options.Value.MaxFileSizeBytes, demo.FileSizeBytes);
        try
        {
            await using var bounded = new BoundedUploadStream(http.Request.Body, demo.FileSizeBytes);
            var bytes = await storage.SaveAsync(bounded, demo.SecureStorageKey, ".mp4", demo.ContentType, ct);
            if (bytes != demo.FileSizeBytes)
            {
                await storage.DeleteAsync(demo.SecureStorageKey, ct);
                return Results.Problem(statusCode: 400, title: "Upload size mismatch");
            }
            demo.UploadedAtUtc = DateTimeOffset.UtcNow;
            try { await db.SaveChangesAsync(ct); }
            catch
            {
                await storage.DeleteAsync(demo.SecureStorageKey, CancellationToken.None);
                throw;
            }
            return Results.NoContent();
        }
        catch (InvalidDataException)
        {
            return Results.Problem(statusCode: 413, title: "Demo upload exceeds declared size");
        }
        catch (StorageObjectAlreadyExistsException)
        { return Results.Problem(statusCode: 409, title: "Upload already exists"); }
        catch (EndOfStreamException)
        { return Results.Problem(statusCode: 400, title: "Upload size mismatch"); }
        catch (IOException) { return Results.Problem(statusCode: 503, title: "Demo storage unavailable"); }
    }

    private static async Task<IResult> Complete(Guid demoId, ClaimsPrincipal principal,
        URGuruDbContext db, IPrivateStorageProvider storage, IHostEnvironment environment, CancellationToken ct)
    {
        if (!LocalReady(environment, storage)) return Results.Problem(statusCode: 503);
        var owner = await Owner(principal, db, ct);
        var demo = await db.DemoVideos.SingleOrDefaultAsync(d => d.Id == demoId && d.TeacherProfileId == owner, ct);
        if (demo is null) return Results.NotFound();
        if (demo.ProcessingStatus == DemoVideoProcessingStatus.Processing)
            return Results.Ok(Completed(demo));
        if (demo.ProcessingStatus != DemoVideoProcessingStatus.Uploading ||
            demo.UploadedAtUtc is null || demo.UploadExpiresAtUtc <= DateTimeOffset.UtcNow)
            return Results.Problem(statusCode: 409, title: "Upload incomplete or expired");
        await using var asset = await storage.OpenReadAsync(demo.SecureStorageKey, ct);
        if (asset is null || !asset.CanSeek || asset.Length != demo.FileSizeBytes)
            return Results.Problem(statusCode: 409, title: "Uploaded asset missing or mismatched");
        var header = new byte[12];
        if (await asset.ReadAtLeastAsync(header, 12, throwOnEndOfStream: false, ct) != 12 ||
            header[4] != (byte)'f' || header[5] != (byte)'t' ||
            header[6] != (byte)'y' || header[7] != (byte)'p')
            return Results.Problem(statusCode: 409, title: "Unsupported video bytes");
        // No scanner or transcoder is configured. Processing remains pending and cannot be published.
        demo.ProcessingStatus = DemoVideoProcessingStatus.Processing;
        await db.SaveChangesAsync(ct);
        return Results.Ok(Completed(demo));
    }

    private static CompleteDemoResponse Completed(DemoVideo demo) => new(demo.Id,
        demo.ProcessingStatus.ToString(), demo.ModerationStatus.ToString(),
        new TeacherDemoDto(demo.Id, demo.ClassOfferingId, demo.Title, demo.Description,
            demo.DurationSeconds, demo.ProcessingStatus.ToString(), demo.ModerationStatus.ToString(),
            demo.RejectionReason, demo.PublishedAtUtc, demo.ReviewedAtUtc, demo.CreatedAtUtc));

    private static async Task<IResult> ListOwn(Guid classId, ClaimsPrincipal principal, URGuruDbContext db, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        var teacherId = await Owner(principal, db, ct);
        if (teacherId is null) return Results.Forbid();
        var ownsClass = await db.ClassOfferings.AsNoTracking().AnyAsync(c => c.Id == classId && c.TeacherProfileId == teacherId.Value, ct);
        if (!ownsClass) return Results.NotFound();
        var rows = await db.DemoVideos.AsNoTracking()
            .Where(d => d.ClassOfferingId == classId && d.TeacherProfileId == teacherId.Value)
            .OrderByDescending(d => d.CreatedAtUtc)
            .Take(50)
            .Select(d => new TeacherDemoDto(d.Id, d.ClassOfferingId, d.Title, d.Description,
                d.DurationSeconds, d.ProcessingStatus.ToString(), d.ModerationStatus.ToString(),
                d.RejectionReason, d.PublishedAtUtc, d.ReviewedAtUtc, d.CreatedAtUtc))
            .ToArrayAsync(ct);
        return Results.Ok(rows);
    }

    private static async Task<IResult> List(Guid classId, URGuruDbContext db, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!await db.PublicDemos().AnyAsync(d => d.ClassOfferingId == classId, ct) &&
            !await db.ClassOfferings.AnyAsync(c => c.Id == classId && c.Status == ClassStatus.Published &&
                db.TeacherProfiles.Any(t => t.Id == c.TeacherProfileId &&
                    t.VerificationStatus == VerificationStatus.Approved &&
                    db.Users.Any(u => u.Id == t.UserId && u.IsActive && u.SuspendedAtUtc == null)), ct))
            return Results.NotFound();
        var rows = await db.PublicDemos().Where(d => d.ClassOfferingId == classId)
            .OrderBy(d => d.CreatedAtUtc).ThenBy(d => d.Id).Take(50)
            .Select(d => new PublicDemoVideoDto(d.Id, d.Title, d.Description, d.DurationSeconds)).ToArrayAsync(ct);
        return Results.Ok(rows);
    }

    private static async Task<IResult> Playback(Guid demoId, URGuruDbContext db,
        IPrivateStorageProvider storage, IHostEnvironment environment, IDataProtectionProvider protection,
        IOptions<DemoOptions> options, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        var demo = await db.PublicDemos().SingleOrDefaultAsync(d => d.Id == demoId, ct);
        if (demo is null) return Results.NotFound();
        if (!LocalReady(environment, storage)) return Results.Problem(statusCode: 503);
        try
        {
            if (!await storage.ExistsAsync(demo.SecureStorageKey, ct)) return Results.NotFound();
        }
        catch (IOException) { return Results.Problem(statusCode: 503, title: "Demo storage unavailable"); }
        catch (UnauthorizedAccessException) { return Results.Problem(statusCode: 503, title: "Demo storage unavailable"); }
        var expires = DateTimeOffset.UtcNow.AddSeconds(options.Value.PlaybackExpirySeconds);
        var token = protection.CreateProtector("demo-playback-v1").ToTimeLimitedDataProtector()
            .Protect(demo.Id.ToString("N"), expires);
        return Results.Ok(new PlaybackResponse($"/api/v1/demos/{demo.Id}/stream?token={Uri.EscapeDataString(token)}", expires));
    }

    private static async Task<IResult> Stream(Guid demoId, string token, URGuruDbContext db,
        IPrivateStorageProvider storage, IHostEnvironment environment, IDataProtectionProvider protection,
        HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!LocalReady(environment, storage)) return Results.Problem(statusCode: 503);
        try
        {
            if (protection.CreateProtector("demo-playback-v1").ToTimeLimitedDataProtector()
                .Unprotect(token) != demoId.ToString("N")) return Results.NotFound();
        }
        catch (System.Security.Cryptography.CryptographicException) { return Results.NotFound(); }
        var demo = await db.PublicDemos().SingleOrDefaultAsync(d => d.Id == demoId, ct);
        if (demo is null) return Results.NotFound();
        Stream? asset;
        try { asset = await storage.OpenReadAsync(demo.SecureStorageKey, ct); }
        catch (IOException) { return Results.Problem(statusCode: 503, title: "Demo storage unavailable"); }
        catch (UnauthorizedAccessException) { return Results.Problem(statusCode: 503, title: "Demo storage unavailable"); }
        return asset is null ? Results.NotFound() : Results.File(asset, demo.ContentType, enableRangeProcessing: true);
    }

    private sealed class BoundedUploadStream(Stream inner, long limit) : Stream
    {
        private long _read;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var remaining = limit - _read;
            var count = await inner.ReadAsync(buffer[..(int)Math.Min(buffer.Length, remaining + 1)], cancellationToken);
            if (count == 0 && _read < limit) throw new EndOfStreamException("Upload ended early");
            _read += count;
            if (_read > limit) throw new InvalidDataException("Upload too large");
            return count;
        }
        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
