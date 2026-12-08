using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.LearningResources.Domain;

namespace URGuru.Api.Resources;

public static class CatalogResourceEndpoints
{
    private const long MaxPdfSizeBytes = 20 * 1024 * 1024; // 20 MB
    private static readonly string[] AllowedMediums = ["Tamil", "Sinhala", "English"];

    public static IEndpointRouteBuilder MapCatalogResourceEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin/resources")
            .WithTags("CatalogResources")
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);

        admin.MapGet("", AdminList);
        admin.MapPost("", AdminCreate);
        admin.MapPut("/{id:guid}", AdminUpdate);
        admin.MapPost("/{id:guid}/file", AdminUploadFile)
            .DisableAntiforgery()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxPdfSizeBytes + 1024 * 64));
        admin.MapPatch("/{id:guid}/status", AdminChangeStatus);

        var student = app.MapGroup("/api/v1/resources/catalog")
            .WithTags("CatalogResources")
            .RequireAuthorization();

        student.MapGet("", StudentList);
        student.MapGet("/subjects", ListSubjects);
        student.MapGet("/{id:guid}/view", StudentViewPdf);

        return app;
    }

    private static async Task<IResult> AdminList(
        URGuruDbContext db,
        string? category = null,
        Guid? subjectId = null,
        string? medium = null,
        string? status = null,
        string? search = null,
        int page = 1,
        int pageSize = 24,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = from r in db.CatalogResources.AsNoTracking()
                    join s in db.Subjects.AsNoTracking() on r.SubjectId equals s.Id
                    select new { Resource = r, SubjectName = s.Name };

        if (!string.IsNullOrWhiteSpace(category) && Enum.TryParse<CatalogResourceCategory>(category, true, out var parsedCategory))
            query = query.Where(x => x.Resource.Category == parsedCategory);

        if (subjectId.HasValue && subjectId.Value != Guid.Empty)
            query = query.Where(x => x.Resource.SubjectId == subjectId.Value);

        if (!string.IsNullOrWhiteSpace(medium))
        {
            var normalizedMedium = medium.Trim().ToLower();
            query = query.Where(x => x.Resource.Medium.ToLower() == normalizedMedium);
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<CatalogResourceStatus>(status, true, out var parsedStatus))
            query = query.Where(x => x.Resource.Status == parsedStatus);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x =>
                x.Resource.Title.ToLower().Contains(term) ||
                x.Resource.PublisherOrSource.ToLower().Contains(term) ||
                (x.Resource.Description != null && x.Resource.Description.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.Resource.UpdatedAtUtc)
            .ThenBy(x => x.Resource.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AdminCatalogResourceDto(
                x.Resource.Id,
                x.Resource.Title,
                x.Resource.Category.ToString(),
                x.Resource.SubjectId,
                x.SubjectName,
                x.Resource.Medium,
                x.Resource.PublisherOrSource,
                x.Resource.Description,
                x.Resource.UnitRange,
                x.Resource.SyllabusEdition,
                x.Resource.SourceType.ToString(),
                x.Resource.ExternalUrl,
                x.Resource.OriginalFileName,
                x.Resource.ContentType,
                x.Resource.FileSizeBytes,
                !string.IsNullOrWhiteSpace(x.Resource.SecureStorageKey),
                x.Resource.RedistributionBasis,
                x.Resource.Version,
                x.Resource.Status.ToString(),
                x.Resource.CreatedAtUtc,
                x.Resource.UpdatedAtUtc,
                x.Resource.PublishedAtUtc))
            .ToListAsync(ct);

        return Results.Ok(new CatalogResourcePageResponse<AdminCatalogResourceDto>(items, totalCount, page, pageSize));
    }

    private static async Task<IResult> AdminCreate(
        CatalogResourceUpsertRequest req,
        ClaimsPrincipal user,
        URGuruDbContext db,
        CancellationToken ct)
    {
        var validation = await ValidateUpsertRequest(req, db, requireSourceReady: false, ct);
        if (validation is not null)
            return validation;

        var adminId = TryGetUserId(user);
        if (adminId is null) return Results.Unauthorized();

        var now = DateTimeOffset.UtcNow;
        var entity = new CatalogResource
        {
            Id = Guid.NewGuid(),
            Title = req.Title.Trim(),
            Category = Enum.Parse<CatalogResourceCategory>(req.Category, true),
            SubjectId = req.SubjectId,
            Medium = NormalizeMedium(req.Medium)!,
            PublisherOrSource = req.PublisherOrSource.Trim(),
            Description = TrimOrNull(req.Description),
            UnitRange = TrimOrNull(req.UnitRange),
            SyllabusEdition = TrimOrNull(req.SyllabusEdition),
            SourceType = Enum.Parse<CatalogResourceSourceType>(req.SourceType, true),
            ExternalUrl = TrimOrNull(req.ExternalUrl),
            RedistributionBasis = TrimOrNull(req.RedistributionBasis),
            Version = 1,
            Status = CatalogResourceStatus.Draft,
            CreatedByAdminId = adminId.Value,
            UpdatedByAdminId = adminId.Value,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.CatalogResources.Add(entity);
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = adminId.Value,
            ActionType = "CatalogResourceCreated",
            EntityType = "CatalogResource",
            EntityId = entity.Id.ToString(),
            Description = $"Created draft A/L catalog resource '{entity.Title}' ({entity.Category}, {entity.Medium}).",
            CreatedAtUtc = now
        });

        await db.SaveChangesAsync(ct);

        var subjectName = await db.Subjects.AsNoTracking()
            .Where(s => s.Id == entity.SubjectId)
            .Select(s => s.Name)
            .FirstAsync(ct);

        return Results.Created($"/api/v1/admin/resources/{entity.Id}", ToAdminDto(entity, subjectName));
    }

    private static async Task<IResult> AdminUpdate(
        Guid id,
        CatalogResourceUpsertRequest req,
        ClaimsPrincipal user,
        URGuruDbContext db,
        CancellationToken ct)
    {
        var entity = await db.CatalogResources.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (entity is null) return Results.NotFound();

        var isPublished = entity.Status == CatalogResourceStatus.Published;
        var validation = await ValidateUpsertRequest(req, db, requireSourceReady: isPublished, ct, existing: entity);
        if (validation is not null)
            return validation;

        var adminId = TryGetUserId(user);
        if (adminId is null) return Results.Unauthorized();

        var now = DateTimeOffset.UtcNow;
        entity.Title = req.Title.Trim();
        entity.Category = Enum.Parse<CatalogResourceCategory>(req.Category, true);
        entity.SubjectId = req.SubjectId;
        entity.Medium = NormalizeMedium(req.Medium)!;
        entity.PublisherOrSource = req.PublisherOrSource.Trim();
        entity.Description = TrimOrNull(req.Description);
        entity.UnitRange = TrimOrNull(req.UnitRange);
        entity.SyllabusEdition = TrimOrNull(req.SyllabusEdition);
        entity.SourceType = Enum.Parse<CatalogResourceSourceType>(req.SourceType, true);
        entity.ExternalUrl = TrimOrNull(req.ExternalUrl);
        entity.RedistributionBasis = TrimOrNull(req.RedistributionBasis);
        entity.UpdatedByAdminId = adminId.Value;
        entity.UpdatedAtUtc = now;

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = adminId.Value,
            ActionType = "CatalogResourceUpdated",
            EntityType = "CatalogResource",
            EntityId = entity.Id.ToString(),
            Description = $"Updated A/L catalog resource '{entity.Title}' ({entity.Status}).",
            CreatedAtUtc = now
        });

        await db.SaveChangesAsync(ct);

        var subjectName = await db.Subjects.AsNoTracking()
            .Where(s => s.Id == entity.SubjectId)
            .Select(s => s.Name)
            .FirstAsync(ct);

        return Results.Ok(ToAdminDto(entity, subjectName));
    }

    private static async Task<IResult> AdminUploadFile(
        Guid id,
        HttpRequest request,
        ClaimsPrincipal user,
        URGuruDbContext db,
        IPrivateStorageProvider storage,
        CancellationToken ct)
    {
        var entity = await db.CatalogResources.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (entity is null) return Results.NotFound();

        var adminId = TryGetUserId(user);
        if (adminId is null) return Results.Unauthorized();

        Stream? sourceStream = null;
        string rawFileName;
        string? redistributionBasis = null;
        long? declaredLength = null;

        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
            if (file is null || file.Length <= 0)
                return Results.BadRequest(new { error = "A non-empty PDF file is required." });

            if (file.Length > MaxPdfSizeBytes)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            rawFileName = file.FileName;
            declaredLength = file.Length;
            sourceStream = file.OpenReadStream();
            if (form.TryGetValue("redistributionBasis", out var basisVal))
                redistributionBasis = TrimOrNull(basisVal.ToString());
        }
        else
        {
            rawFileName = request.Query["fileName"].FirstOrDefault() ?? "resource.pdf";
            redistributionBasis = TrimOrNull(request.Query["redistributionBasis"].FirstOrDefault());
            if (request.ContentLength.HasValue && request.ContentLength.Value > MaxPdfSizeBytes)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            sourceStream = request.Body;
        }

        await using var streamToDispose = request.HasFormContentType ? sourceStream : null;

        var safeFileName = Path.GetFileName(rawFileName);
        if (!safeFileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest(new { error = "Only .pdf files are permitted." });

        // Read & validate %PDF- header + max size in memory-bounded buffer before writing to storage
        var header = new byte[5];
        var headerRead = await ReadAtMostAsync(sourceStream, header, 0, header.Length, ct);
        if (headerRead < 5 || Encoding.ASCII.GetString(header, 0, 5) != "%PDF-")
            return Results.BadRequest(new { error = "Invalid file signature. Only valid PDF files are accepted." });

        using var buffer = new MemoryStream();
        await buffer.WriteAsync(header.AsMemory(0, headerRead), ct);
        var chunk = new byte[81920];
        long totalBytes = headerRead;
        while (true)
        {
            var read = await sourceStream.ReadAsync(chunk.AsMemory(0, chunk.Length), ct);
            if (read <= 0) break;
            totalBytes += read;
            if (totalBytes > MaxPdfSizeBytes)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }

        if (declaredLength.HasValue && totalBytes == 0)
            return Results.BadRequest(new { error = "Uploaded PDF file is empty." });

        buffer.Position = 0;
        var nextVersion = string.IsNullOrWhiteSpace(entity.SecureStorageKey) ? entity.Version : entity.Version + 1;
        var newStorageKey = $"catalog-resources/{entity.Id:N}/v{nextVersion}-{Guid.NewGuid():N}.pdf";

        await storage.SaveAsync(buffer, newStorageKey, ".pdf", "application/pdf", ct);

        var now = DateTimeOffset.UtcNow;
        entity.SourceType = CatalogResourceSourceType.UploadedPdf;
        entity.SecureStorageKey = newStorageKey;
        entity.OriginalFileName = safeFileName;
        entity.ContentType = "application/pdf";
        entity.FileSizeBytes = totalBytes;
        entity.Version = nextVersion;
        if (redistributionBasis is not null)
            entity.RedistributionBasis = redistributionBasis;
        entity.UpdatedByAdminId = adminId.Value;
        entity.UpdatedAtUtc = now;

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = adminId.Value,
            ActionType = "CatalogResourceFileUploaded",
            EntityType = "CatalogResource",
            EntityId = entity.Id.ToString(),
            Description = $"Uploaded PDF '{safeFileName}' (v{nextVersion}, {totalBytes} bytes) for '{entity.Title}'.",
            CreatedAtUtc = now
        });

        await db.SaveChangesAsync(ct);

        var subjectName = await db.Subjects.AsNoTracking()
            .Where(s => s.Id == entity.SubjectId)
            .Select(s => s.Name)
            .FirstAsync(ct);

        return Results.Ok(ToAdminDto(entity, subjectName));
    }

    private static async Task<IResult> AdminChangeStatus(
        Guid id,
        CatalogResourceStatusRequest req,
        ClaimsPrincipal user,
        URGuruDbContext db,
        CancellationToken ct)
    {
        if (!Enum.TryParse<CatalogResourceStatus>(req.Status, true, out var targetStatus))
            return Results.BadRequest(new { error = "Invalid status. Expected Draft, Published, Unpublished, or Archived." });

        var entity = await db.CatalogResources.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (entity is null) return Results.NotFound();

        var adminId = TryGetUserId(user);
        if (adminId is null) return Results.Unauthorized();

        if (targetStatus == CatalogResourceStatus.Published)
        {
            if (entity.SourceType == CatalogResourceSourceType.ExternalUrl && !IsValidHttpsUrl(entity.ExternalUrl))
                return Results.BadRequest(new { error = "A valid https:// official source URL is required before publishing." });

            if (entity.SourceType == CatalogResourceSourceType.UploadedPdf &&
                (string.IsNullOrWhiteSpace(entity.SecureStorageKey) || (entity.FileSizeBytes ?? 0) <= 0))
                return Results.BadRequest(new { error = "A validated PDF upload is required before publishing." });
        }

        var now = DateTimeOffset.UtcNow;
        var previousStatus = entity.Status;
        entity.Status = targetStatus;
        if (targetStatus == CatalogResourceStatus.Published)
            entity.PublishedAtUtc ??= now;
        entity.UpdatedByAdminId = adminId.Value;
        entity.UpdatedAtUtc = now;

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = adminId.Value,
            ActionType = "CatalogResourceStatusChanged",
            EntityType = "CatalogResource",
            EntityId = entity.Id.ToString(),
            Description = $"Changed '{entity.Title}' status from {previousStatus} to {targetStatus}.",
            CreatedAtUtc = now
        });

        await db.SaveChangesAsync(ct);

        var subjectName = await db.Subjects.AsNoTracking()
            .Where(s => s.Id == entity.SubjectId)
            .Select(s => s.Name)
            .FirstAsync(ct);

        return Results.Ok(ToAdminDto(entity, subjectName));
    }

    private static async Task<IResult> StudentList(
        URGuruDbContext db,
        string? category = null,
        Guid? subjectId = null,
        string? medium = null,
        string? search = null,
        int page = 1,
        int pageSize = 12,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = from r in db.CatalogResources.AsNoTracking()
                    join s in db.Subjects.AsNoTracking() on r.SubjectId equals s.Id
                    where r.Status == CatalogResourceStatus.Published
                    select new { Resource = r, SubjectName = s.Name };

        if (!string.IsNullOrWhiteSpace(category) && Enum.TryParse<CatalogResourceCategory>(category, true, out var parsedCategory))
            query = query.Where(x => x.Resource.Category == parsedCategory);

        if (subjectId.HasValue && subjectId.Value != Guid.Empty)
            query = query.Where(x => x.Resource.SubjectId == subjectId.Value);

        if (!string.IsNullOrWhiteSpace(medium))
        {
            var normalizedMedium = medium.Trim().ToLower();
            query = query.Where(x => x.Resource.Medium.ToLower() == normalizedMedium);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x =>
                x.Resource.Title.ToLower().Contains(term) ||
                x.Resource.PublisherOrSource.ToLower().Contains(term) ||
                (x.Resource.Description != null && x.Resource.Description.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.Resource.PublishedAtUtc ?? x.Resource.CreatedAtUtc)
            .ThenBy(x => x.Resource.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new StudentCatalogResourceDto(
                x.Resource.Id,
                x.Resource.Title,
                x.Resource.Category.ToString(),
                x.Resource.SubjectId,
                x.SubjectName,
                x.Resource.Medium,
                x.Resource.PublisherOrSource,
                x.Resource.Description,
                x.Resource.UnitRange,
                x.Resource.SyllabusEdition,
                x.Resource.SourceType.ToString(),
                x.Resource.SourceType == CatalogResourceSourceType.ExternalUrl ? x.Resource.ExternalUrl : null,
                x.Resource.SourceType == CatalogResourceSourceType.UploadedPdf ? x.Resource.OriginalFileName : null,
                x.Resource.SourceType == CatalogResourceSourceType.UploadedPdf ? x.Resource.FileSizeBytes : null,
                x.Resource.SourceType == CatalogResourceSourceType.UploadedPdf && !string.IsNullOrWhiteSpace(x.Resource.SecureStorageKey),
                x.Resource.PublishedAtUtc ?? x.Resource.CreatedAtUtc))
            .ToListAsync(ct);

        return Results.Ok(new CatalogResourcePageResponse<StudentCatalogResourceDto>(items, totalCount, page, pageSize));
    }

    private static async Task<IResult> ListSubjects(
        URGuruDbContext db,
        CancellationToken ct)
    {
        var subjects = await db.Subjects.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Code, s.Name })
            .ToListAsync(ct);

        return Results.Ok(subjects);
    }

    private static async Task<IResult> StudentViewPdf(
        Guid id,
        HttpContext httpContext,
        URGuruDbContext db,
        IPrivateStorageProvider storage,
        CancellationToken ct)
    {
        var resource = await db.CatalogResources.AsNoTracking()
            .SingleOrDefaultAsync(r =>
                r.Id == id &&
                r.Status == CatalogResourceStatus.Published &&
                r.SourceType == CatalogResourceSourceType.UploadedPdf &&
                r.SecureStorageKey != null, ct);

        if (resource is null || string.IsNullOrWhiteSpace(resource.SecureStorageKey))
            return Results.NotFound();

        var stream = await storage.OpenReadAsync(resource.SecureStorageKey, ct);
        if (stream is null)
            return Results.NotFound();

        httpContext.Response.Headers.CacheControl = "no-store";
        httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";

        return Results.File(stream, "application/pdf");
    }

    private static async Task<IResult?> ValidateUpsertRequest(
        CatalogResourceUpsertRequest req,
        URGuruDbContext db,
        bool requireSourceReady,
        CancellationToken ct,
        CatalogResource? existing = null)
    {
        if (string.IsNullOrWhiteSpace(req.Title) || req.Title.Trim().Length > 200)
            return Results.BadRequest(new { error = "Title is required (max 200 characters)." });

        if (!Enum.TryParse<CatalogResourceCategory>(req.Category, true, out _))
            return Results.BadRequest(new { error = "Category must be ResourceBook, SubjectNote, or ShortNote." });

        if (NormalizeMedium(req.Medium) is null)
            return Results.BadRequest(new { error = "Medium must be Tamil, Sinhala, or English." });

        if (string.IsNullOrWhiteSpace(req.PublisherOrSource) || req.PublisherOrSource.Trim().Length > 200)
            return Results.BadRequest(new { error = "Publisher or official source is required (max 200 characters)." });

        if (!Enum.TryParse<CatalogResourceSourceType>(req.SourceType, true, out var sourceType))
            return Results.BadRequest(new { error = "SourceType must be ExternalUrl or UploadedPdf." });

        var subjectExists = await db.Subjects.AsNoTracking().AnyAsync(s => s.Id == req.SubjectId && s.IsActive, ct);
        if (!subjectExists)
            return Results.BadRequest(new { error = "Selected subject was not found or is inactive." });

        var trimmedUrl = TrimOrNull(req.ExternalUrl);
        if (sourceType == CatalogResourceSourceType.ExternalUrl)
        {
            if (trimmedUrl is not null && !IsValidHttpsUrl(trimmedUrl))
                return Results.BadRequest(new { error = "Official source URL must be a valid https:// URL." });
            if (requireSourceReady && !IsValidHttpsUrl(trimmedUrl))
                return Results.BadRequest(new { error = "A valid https:// official source URL is required for published external resources." });
        }
        else if (requireSourceReady && string.IsNullOrWhiteSpace(existing?.SecureStorageKey))
        {
            return Results.BadRequest(new { error = "A validated PDF upload is required for published PDF resources." });
        }

        return null;
    }

    private static string? NormalizeMedium(string? medium)
    {
        if (string.IsNullOrWhiteSpace(medium)) return null;
        return AllowedMediums.FirstOrDefault(m => string.Equals(m, medium.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsValidHttpsUrl(string? url) =>
        !string.IsNullOrWhiteSpace(url) &&
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps;

    private static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Guid? TryGetUserId(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(raw, out var parsed) ? parsed : null;
    }

    private static async Task<int> ReadAtMostAsync(Stream stream, byte[] buffer, int offset, int count, CancellationToken ct)
    {
        var total = 0;
        while (total < count)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset + total, count - total), ct);
            if (read <= 0) break;
            total += read;
        }
        return total;
    }

    private static AdminCatalogResourceDto ToAdminDto(CatalogResource r, string subjectName) => new(
        r.Id,
        r.Title,
        r.Category.ToString(),
        r.SubjectId,
        subjectName,
        r.Medium,
        r.PublisherOrSource,
        r.Description,
        r.UnitRange,
        r.SyllabusEdition,
        r.SourceType.ToString(),
        r.ExternalUrl,
        r.OriginalFileName,
        r.ContentType,
        r.FileSizeBytes,
        !string.IsNullOrWhiteSpace(r.SecureStorageKey),
        r.RedistributionBasis,
        r.Version,
        r.Status.ToString(),
        r.CreatedAtUtc,
        r.UpdatedAtUtc,
        r.PublishedAtUtc);

    public sealed record CatalogResourceUpsertRequest(
        string Title,
        string Category,
        Guid SubjectId,
        string Medium,
        string PublisherOrSource,
        string? Description,
        string? UnitRange,
        string? SyllabusEdition,
        string SourceType,
        string? ExternalUrl,
        string? RedistributionBasis);

    public sealed record CatalogResourceStatusRequest(string Status);

    public sealed record AdminCatalogResourceDto(
        Guid Id,
        string Title,
        string Category,
        Guid SubjectId,
        string SubjectName,
        string Medium,
        string PublisherOrSource,
        string? Description,
        string? UnitRange,
        string? SyllabusEdition,
        string SourceType,
        string? ExternalUrl,
        string? OriginalFileName,
        string? ContentType,
        long? FileSizeBytes,
        bool HasUploadedPdf,
        string? RedistributionBasis,
        int Version,
        string Status,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset UpdatedAtUtc,
        DateTimeOffset? PublishedAtUtc);

    public sealed record StudentCatalogResourceDto(
        Guid Id,
        string Title,
        string Category,
        Guid SubjectId,
        string SubjectName,
        string Medium,
        string PublisherOrSource,
        string? Description,
        string? UnitRange,
        string? SyllabusEdition,
        string SourceType,
        string? ExternalUrl,
        string? OriginalFileName,
        long? FileSizeBytes,
        bool HasUploadedPdf,
        DateTimeOffset PublishedAtUtc);

    public sealed record CatalogResourcePageResponse<T>(
        IReadOnlyList<T> Items,
        int TotalCount,
        int Page,
        int PageSize);

}
