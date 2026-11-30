using Microsoft.EntityFrameworkCore;
using URGuru.Api.Common;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Abstractions;
using URGuru.Modules.QuestionBank.Domain;

namespace URGuru.Api.Xact;

public sealed record XactQuestionPreview(string QuestionId, string? PaperId, string TopicId, int? Year, string Medium,
    string Stem, IReadOnlyList<string> Options);
public sealed record XactSourceStatusResponse(bool Reachable, string ProviderCode, string Mode, string? Detail,
    string PermissionStatus, string? PermissionReference, string CachingPolicy);

/// <summary>Shared XACT helpers: source row resolution and subject code mapping.</summary>
public static class XactSupport
{
    public const int MaxQuestionsPerExam = 100;

    public static async Task<ExternalQuestionSource> SourceRowAsync(URGuruDbContext db, IXactQuestionSource source,
        CancellationToken ct)
    {
        var row = await db.ExternalQuestionSources.SingleOrDefaultAsync(s => s.ProviderCode == source.ProviderCode, ct);
        if (row is not null) return row;
        row = new ExternalQuestionSource
        {
            Id = Guid.NewGuid(), ProviderCode = source.ProviderCode,
            DisplayName = source.ProviderCode == "EXAM_MUNNODI" ? "Exam Munnodi External Question Provider"
                : "Development sandbox question catalogue",
            PermissionStatus = "PendingReview", AllowedCachingPolicy = "ReferenceOnly"
        };
        db.ExternalQuestionSources.Add(row);
        return row;
    }

    public static Task<string?> SubjectCodeAsync(URGuruDbContext db, Guid subjectId, CancellationToken ct) =>
        db.Subjects.Where(s => s.Id == subjectId && s.IsActive).Select(s => (string?)s.Code).SingleOrDefaultAsync(ct);

    public static XactQuestionPreview ToPreview(XactSourceQuestion q) =>
        new(q.QuestionId, q.PaperId, q.TopicId, q.Year, q.Medium, q.Stem, q.Options);

    public static IResult Unavailable() =>
        ApiCommon.Problem(503, "Question source unavailable", "The XACT question source is not reachable or configured.");
}

public static class XactCatalogEndpoints
{
    public static IEndpointRouteBuilder MapXactCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/xact/catalog").WithTags("XACT Source").NoStore()
            .RequireAuthorization(AuthorizationPolicies.ActiveUser);
        group.MapGet("/papers", Papers).Produces<IReadOnlyList<XactSourcePaper>>(200).ProducesProblem(400)
            .ProducesProblem(503).WithSummary("List external past papers")
            .WithDescription("Last five years of papers from the external source, filtered by subject, year and medium.");
        group.MapGet("/topics", Topics).Produces<IReadOnlyList<XactSourceTopic>>(200).ProducesProblem(503)
            .WithSummary("List source topics");
        group.MapGet("/questions", Questions).Produces<IReadOnlyList<XactQuestionPreview>>(200).ProducesProblem(400)
            .ProducesProblem(503).WithSummary("Get eligible question previews")
            .WithDescription("Normalised previews. Answer keys and explanations are never returned before submission.");
        group.MapGet("/status", Status).RequireAuthorization(AuthorizationPolicies.AdminOnly)
            .Produces<XactSourceStatusResponse>(200).WithSummary("Check source connectivity");
        return app;
    }

    private static async Task<(string? Code, IResult? Error)> ResolveSubjectAsync(URGuruDbContext db, Guid? subjectId,
        CancellationToken ct)
    {
        if (subjectId is null) return (null, null);
        var code = await XactSupport.SubjectCodeAsync(db, subjectId.Value, ct);
        return code is null ? (null, ApiCommon.Problem(400, "Unknown subject")) : (code, null);
    }

    private static async Task<IResult> Papers(Guid? subjectId, int? year, string? medium, URGuruDbContext db,
        IXactQuestionSource source, TimeProvider time, CancellationToken ct)
    {
        var (code, error) = await ResolveSubjectAsync(db, subjectId, ct);
        if (error is not null) return error;
        var currentYear = time.GetUtcNow().Year;
        if (year is not null && (year < currentYear - 5 || year > currentYear))
            return ApiCommon.Problem(400, "Invalid year", "Only the last five years of papers are available.");
        if (!source.IsAvailable) return XactSupport.Unavailable();
        try
        {
            var papers = await source.GetPapersAsync(code, year, ApiCommon.Clean(medium), ct);
            return Results.Ok(papers.Where(p => p.Year >= currentYear - 5).OrderByDescending(p => p.Year)
                .ThenBy(p => p.SubjectCode).ThenBy(p => p.Medium).ToList());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return XactSupport.Unavailable();
        }
    }

    private static async Task<IResult> Topics(Guid? subjectId, URGuruDbContext db, IXactQuestionSource source,
        CancellationToken ct)
    {
        var (code, error) = await ResolveSubjectAsync(db, subjectId, ct);
        if (error is not null) return error;
        if (!source.IsAvailable) return XactSupport.Unavailable();
        try { return Results.Ok(await source.GetTopicsAsync(code, ct)); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return XactSupport.Unavailable();
        }
    }

    private static async Task<IResult> Questions(Guid subjectId, string? medium, string? paperId, string? topicIds,
        int? year, int? limit, URGuruDbContext db, IXactQuestionSource source, CancellationToken ct)
    {
        var code = await XactSupport.SubjectCodeAsync(db, subjectId, ct);
        if (code is null) return ApiCommon.Problem(400, "Unknown subject");
        var take = limit ?? 20;
        if (take is < 1 or > 50) return ApiCommon.Problem(400, "Invalid limit", "limit must be between 1 and 50.");
        if (!source.IsAvailable) return XactSupport.Unavailable();
        var topics = topicIds?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        try
        {
            var rows = await source.GetQuestionsAsync(new XactQuestionQuery(code, ApiCommon.Clean(medium),
                ApiCommon.Clean(paperId), topics, year, take), ct);
            return Results.Ok(rows.Select(XactSupport.ToPreview).ToList());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return XactSupport.Unavailable();
        }
    }

    private static async Task<IResult> Status(URGuruDbContext db, IXactQuestionSource source, CancellationToken ct)
    {
        var health = await source.CheckHealthAsync(ct);
        var row = await db.ExternalQuestionSources.AsNoTracking()
            .SingleOrDefaultAsync(s => s.ProviderCode == source.ProviderCode, ct);
        return Results.Ok(new XactSourceStatusResponse(health.Reachable, health.ProviderCode, health.Mode, health.Detail,
            row?.PermissionStatus ?? "PendingReview", row?.PermissionReference, row?.AllowedCachingPolicy ?? "ReferenceOnly"));
    }
}
