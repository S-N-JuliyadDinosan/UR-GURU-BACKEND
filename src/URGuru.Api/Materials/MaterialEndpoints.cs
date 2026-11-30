using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.ObjectStorage;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.LearningResources.Domain;

namespace URGuru.Api.Materials;

public sealed class MaterialOptions
{
    public const string SectionName = "Materials";
    public long MaxFileSizeBytes { get; set; } = 20 * 1024 * 1024;
    public int DownloadExpirySeconds { get; set; } = 120;
}

public sealed record MaterialResponse(Guid Id, Guid ClassId, Guid? BatchId, string Title, string Description,
    string FileName, string ContentType, long FileSizeBytes, string Status, DateTimeOffset CreatedAtUtc,
    DateTimeOffset? WithdrawnAtUtc);
public sealed record MaterialDownloadResponse(string Url, DateTimeOffset ExpiresAtUtc);
public sealed record UpdateMaterialStatusRequest(string Status, string? Reason);

public static class MaterialEndpoints
{
    private const string ProtectorPurpose = "material-download-v1";

    public static IEndpointRouteBuilder MapMaterialEndpoints(this IEndpointRouteBuilder app)
    {
        var teacher = app.MapGroup("/api/v1/teacher").WithTags("Resources").NoStore()
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher);
        teacher.MapPost("/classes/{classId:guid}/materials", Upload)
            .Accepts<IFormFile>("multipart/form-data").Produces<MaterialResponse>(201).ProducesProblem(400)
            .Produces(401).Produces(403).ProducesProblem(404).ProducesProblem(413).ProducesProblem(503)
            .WithSummary("Upload learning material")
            .WithDescription("multipart/form-data with 'file' (PDF), 'title', optional 'description' and 'batchId'. Stored privately.");
        teacher.MapPatch("/materials/{materialId:guid}/status", SetStatus)
            .Produces<MaterialResponse>(200).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409)
            .WithSummary("Withdraw/archive material");

        var shared = app.MapGroup("/api/v1").WithTags("Resources").NoStore();
        shared.MapGet("/classes/{classId:guid}/materials", List).RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<IReadOnlyList<MaterialResponse>>(200).ProducesProblem(404).WithSummary("List class materials");
        shared.MapGet("/materials/{materialId:guid}/download", Download)
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<MaterialDownloadResponse>(200).ProducesProblem(404).ProducesProblem(503)
            .WithSummary("Download protected file")
            .WithDescription("Authorizes the caller, then returns a short-lived signed URL for the file.");
        shared.MapGet("/materials/{materialId:guid}/file", File).AllowAnonymous().ExcludeFromDescription();
        return app;
    }

    private static MaterialResponse ToResponse(LearningMaterial m) => new(m.Id, m.ClassOfferingId, m.BatchId, m.Title,
        m.Description, m.OriginalFileName, m.ContentType, m.FileSizeBytes, m.Status.ToString(), m.CreatedAtUtc,
        m.WithdrawnAtUtc);

    private static bool StorageReady(IHostEnvironment env, IPrivateStorageProvider storage) =>
        storage.IsAvailable && (env.IsDevelopment() || storage is not LocalPrivateStorageProvider);

    private static async Task<IResult> Upload(Guid classId, HttpRequest http, ClaimsPrincipal principal,
        URGuruDbContext db, IPrivateStorageProvider storage, IHostEnvironment env, IOptions<MaterialOptions> options,
        TimeProvider time, CancellationToken ct)
    {
        if (!StorageReady(env, storage)) return ApiCommon.Problem(503, "Material storage unavailable");
        if (principal.UserId() is not { } userId) return Results.Unauthorized();
        var teacher = await db.ApprovedTeacherAsync(userId, ct);
        if (teacher is null) return ApiCommon.NotFound("Class");
        var cls = await db.ClassOfferings.SingleOrDefaultAsync(c => c.Id == classId &&
            c.TeacherProfileId == teacher.Id && c.Status != ClassStatus.Archived, ct);
        if (cls is null) return ApiCommon.NotFound("Class");
        if (!http.HasFormContentType) return ApiCommon.Problem(400, "Multipart form required");
        var max = options.Value.MaxFileSizeBytes;
        if (http.ContentLength > max + 64 * 1024)
            return ApiCommon.Problem(413, "File too large", $"Maximum size is {max / (1024 * 1024)} MB.");
        IFormCollection form;
        try { form = await http.ReadFormAsync(ct); }
        catch (InvalidDataException) { return ApiCommon.Problem(413, "File too large"); }
        var file = form.Files.GetFile("file");
        var title = ApiCommon.Clean(form["title"]);
        var description = form["description"].ToString().Trim();
        if (file is null || file.Length == 0) return ApiCommon.Problem(400, "File required");
        if (title is null || title.Length > 200 || description.Length > 2000)
            return ApiCommon.Problem(400, "Invalid metadata", "Title (max 200) is required; description max 2000.");
        if (file.Length > max) return ApiCommon.Problem(413, "File too large", $"Maximum size is {max / (1024 * 1024)} MB.");
        var fileName = Path.GetFileName(file.FileName);
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var declared = file.ContentType?.ToLowerInvariant() ?? "";
        var isPdf = extension == ".pdf" && declared == "application/pdf";
        // Some browsers/OSes without Office installed send application/octet-stream for .pptx; the content check decides.
        var isPptx = extension == ".pptx" && declared is PptxContentType or "application/octet-stream";
        if (!isPdf && !isPptx)
            return ApiCommon.Problem(400, "Unsupported file type", "Only PDF and PowerPoint (.pptx) materials are accepted.");
        Guid? batchId = null;
        if (!string.IsNullOrWhiteSpace(form["batchId"]))
        {
            if (!Guid.TryParse(form["batchId"], out var parsed) ||
                !await db.ClassBatches.AnyAsync(b => b.Id == parsed && b.ClassOfferingId == classId, ct))
                return ApiCommon.Problem(400, "Invalid batch", "batchId must belong to this class.");
            batchId = parsed;
        }
        if (isPdf)
        {
            await using var head = file.OpenReadStream();
            var magic = new byte[5];
            if (await head.ReadAtLeastAsync(magic, 5, throwOnEndOfStream: false, ct) != 5 ||
                magic[0] != '%' || magic[1] != 'P' || magic[2] != 'D' || magic[3] != 'F' || magic[4] != '-')
                return ApiCommon.Problem(400, "Unsupported file content", "File is not a valid PDF.");
        }
        else if (!await IsPresentationAsync(file, ct))
            return ApiCommon.Problem(400, "Unsupported file content",
                "File is not a valid PowerPoint presentation (macro-enabled files are not accepted).");
        var contentType = isPdf ? "application/pdf" : PptxContentType;

        var id = Guid.NewGuid();
        var key = $"materials/{id:N}/{Guid.NewGuid():N}{extension}";
        await using (var stream = file.OpenReadStream())
        {
            try { await storage.SaveAsync(stream, key, extension, contentType, ct); }
            catch (IOException) { return ApiCommon.Problem(503, "Material storage unavailable"); }
        }
        var now = time.GetUtcNow();
        var material = new LearningMaterial
        {
            Id = id, ClassOfferingId = classId, BatchId = batchId, UploadedByTeacherId = teacher.Id, Title = title,
            Description = description, OriginalFileName = ApiCommon.Truncate(fileName, 255),
            ContentType = contentType, FileSizeBytes = file.Length, SecureStorageKey = key,
            Status = LearningMaterialStatus.Active, CreatedAtUtc = now
        };
        db.LearningMaterials.Add(material);
        foreach (var studentUser in await (from e in db.EntitledEnrollments(now)
                                           join sp in db.StudentProfiles on e.StudentId equals sp.Id
                                           where e.Batch.ClassOfferingId == classId && (batchId == null || e.BatchId == batchId)
                                           select sp.UserId).Distinct().ToListAsync(ct))
            db.Notify(studentUser, "MaterialPublished", $"New material: {title}",
                $"New learning material was added to '{cls.Title}'.", "LearningMaterial", id, now);
        try { await db.SaveChangesAsync(ct); }
        catch
        {
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }
        return Results.Created($"/api/v1/materials/{id}", ToResponse(material));
    }

    public const string PptxContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation";

    /// <summary>A .pptx is a ZIP (OOXML) package with ppt/presentation.xml and no VBA project.</summary>
    private static async Task<bool> IsPresentationAsync(IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        var magic = new byte[4];
        if (await stream.ReadAtLeastAsync(magic, 4, throwOnEndOfStream: false, ct) != 4 ||
            magic[0] != 'P' || magic[1] != 'K' || magic[2] != 3 || magic[3] != 4) return false;
        try
        {
            await using var zipStream = file.OpenReadStream();
            using var zip = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Read);
            if (zip.Entries.Count > 10_000) return false;
            var names = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return names.Contains("[Content_Types].xml") && names.Contains("ppt/presentation.xml") &&
                   !names.Any(n => n.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase));
        }
        catch (InvalidDataException) { return false; }
    }

    /// <summary>Returns the access scope for a class: Owner (all), Student (entitled batches), or none.</summary>
    private static async Task<(bool Owner, List<Guid>? Batches)> AccessAsync(URGuruDbContext db,
        ClaimsPrincipal principal, Guid classId, DateTimeOffset now, CancellationToken ct)
    {
        if (principal.UserId() is not { } userId) return (false, null);
        if (await db.ApprovedTeacherAsync(userId, ct) is { } teacher &&
            await db.ClassOfferings.AnyAsync(c => c.Id == classId && c.TeacherProfileId == teacher.Id, ct))
            return (true, null);
        if (await db.StudentProfileAsync(userId, ct) is not { } student) return (false, null);
        var batches = await db.EntitledEnrollments(now)
            .Where(e => e.StudentId == student.Id && e.Batch.ClassOfferingId == classId)
            .Select(e => e.BatchId).ToListAsync(ct);
        return (false, batches.Count == 0 ? null : batches);
    }

    private static async Task<IResult> List(Guid classId, ClaimsPrincipal principal, URGuruDbContext db,
        TimeProvider time, CancellationToken ct)
    {
        var (owner, batches) = await AccessAsync(db, principal, classId, time.GetUtcNow(), ct);
        if (!owner && batches is null) return ApiCommon.NotFound("Class");
        var query = db.LearningMaterials.AsNoTracking().Where(m => m.ClassOfferingId == classId);
        if (!owner)
            query = query.Where(m => m.Status == LearningMaterialStatus.Active &&
                (m.BatchId == null || batches!.Contains(m.BatchId.Value)));
        var rows = await query.OrderByDescending(m => m.CreatedAtUtc).ThenBy(m => m.Id).Take(500).ToListAsync(ct);
        return Results.Ok(rows.Select(ToResponse).ToList());
    }

    private static async Task<IResult> Download(Guid materialId, ClaimsPrincipal principal, URGuruDbContext db,
        IDataProtectionProvider protection, IOptions<MaterialOptions> options, IPrivateStorageProvider storage,
        IHostEnvironment env, TimeProvider time, CancellationToken ct)
    {
        var material = await db.LearningMaterials.AsNoTracking().SingleOrDefaultAsync(m => m.Id == materialId, ct);
        if (material is null) return ApiCommon.NotFound("Material");
        var (owner, batches) = await AccessAsync(db, principal, material.ClassOfferingId, time.GetUtcNow(), ct);
        var allowed = owner || (batches is not null && material.Status == LearningMaterialStatus.Active &&
                                (material.BatchId is null || batches.Contains(material.BatchId.Value)));
        if (!allowed) return ApiCommon.NotFound("Material");
        if (!StorageReady(env, storage)) return ApiCommon.Problem(503, "Material storage unavailable");
        var expires = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(options.Value.DownloadExpirySeconds, 10, 600));
        var token = protection.CreateProtector(ProtectorPurpose).ToTimeLimitedDataProtector()
            .Protect(material.Id.ToString("N"), expires);
        return Results.Ok(new MaterialDownloadResponse(
            $"/api/v1/materials/{material.Id}/file?token={Uri.EscapeDataString(token)}", expires));
    }

    private static async Task<IResult> File(Guid materialId, string? token, URGuruDbContext db,
        IDataProtectionProvider protection, IPrivateStorageProvider storage, IHostEnvironment env, HttpContext http,
        CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (string.IsNullOrEmpty(token)) return Results.NotFound();
        try
        {
            if (protection.CreateProtector(ProtectorPurpose).ToTimeLimitedDataProtector().Unprotect(token) !=
                materialId.ToString("N")) return Results.NotFound();
        }
        catch (System.Security.Cryptography.CryptographicException) { return Results.NotFound(); }
        if (!StorageReady(env, storage)) return ApiCommon.Problem(503, "Material storage unavailable");
        var material = await db.LearningMaterials.AsNoTracking().SingleOrDefaultAsync(m => m.Id == materialId, ct);
        if (material is null || material.Status == LearningMaterialStatus.Withdrawn) return Results.NotFound();
        var stream = await storage.OpenReadAsync(material.SecureStorageKey, ct);
        return stream is null ? Results.NotFound()
            : Results.File(stream, material.ContentType, material.OriginalFileName);
    }

    private static async Task<IResult> SetStatus(Guid materialId, UpdateMaterialStatusRequest request,
        ClaimsPrincipal principal, URGuruDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (!ApiCommon.TryParseEnum<LearningMaterialStatus>(request.Status, out var target) || target is null)
            return ApiCommon.Problem(400, "Invalid status", "Status must be Active, Archived or Withdrawn.");
        if (request.Reason?.Length > 500) return ApiCommon.Problem(400, "Reason too long");
        var teacher = await db.ApprovedTeacherAsync(principal.UserId() ?? Guid.Empty, ct);
        var material = teacher is null ? null : await db.LearningMaterials.SingleOrDefaultAsync(m =>
            m.Id == materialId && db.ClassOfferings.Any(c => c.Id == m.ClassOfferingId && c.TeacherProfileId == teacher.Id), ct);
        if (material is null) return ApiCommon.NotFound("Material");
        if (material.Status == target) return Results.Ok(ToResponse(material));
        if (material.Status == LearningMaterialStatus.Withdrawn)
            return ApiCommon.Problem(409, "Material withdrawn", "Withdrawn materials cannot be restored.");
        var now = time.GetUtcNow();
        var before = ToResponse(material);
        material.Status = target.Value;
        if (target == LearningMaterialStatus.Withdrawn) material.WithdrawnAtUtc = now;
        db.Audit(principal.UserId(), $"Material{target}", "LearningMaterial", material.Id,
            ApiCommon.Clean(request.Reason) ?? $"Material set to {target}.", before, ToResponse(material), now);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToResponse(material));
    }
}
