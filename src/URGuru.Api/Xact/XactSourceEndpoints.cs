using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Xact;

public static class XactSourceEndpoints
{
    public static IEndpointRouteBuilder MapXactSourceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/xact/catalog")
            .WithTags("XACT Source");

        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        // MVP-09-001: List approved past papers
        group.MapGet("/papers", async (
            string? subject,
            int? year,
            string? medium,
            XactSourceService service,
            CancellationToken ct) =>
        {
            var papers = await service.GetPapersAsync(subject, year, medium, ct);
            return Results.Ok(papers);
        })
        .RequireAuthorization(AuthorizationPolicies.ActiveUser)
        .Produces<IReadOnlyList<XactPaperSummary>>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status401Unauthorized)
        .WithSummary("Browse approved past papers sourced from verified question bank")
        .WithDescription("Returns only past papers with approved source rights and verified medium-specific questions.");

        // MVP-09-002: List source topics
        group.MapGet("/topics", async (
            string? subject,
            string? medium,
            XactSourceService service,
            CancellationToken ct) =>
        {
            var topics = await service.GetTopicsAsync(subject, medium, ct);
            return Results.Ok(topics);
        })
        .RequireAuthorization(AuthorizationPolicies.ActiveUser)
        .Produces<IReadOnlyList<XactTopicSummary>>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status401Unauthorized)
        .WithSummary("Expose approved subject/medium/topic metadata")
        .WithDescription("Lists topics backed by verified approved questions and answer keys.");

        // MVP-09-003: Get eligible question previews
        group.MapGet("/questions", async (
            string? topicId,
            string? medium,
            int? limit,
            XactSourceService service,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(topicId) || string.IsNullOrWhiteSpace(medium))
            {
                return Results.BadRequest(new { error = "Both topicId and medium query parameters are required." });
            }

            var questions = await service.GetQuestionPreviewsAsync(topicId, medium, limit, ct);
            return Results.Ok(questions);
        })
        .RequireAuthorization(AuthorizationPolicies.ActiveUser)
        .Produces<IReadOnlyList<XactQuestionPreview>>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status401Unauthorized)
        .WithSummary("Preview approved questions without exposing answer keys pre-submit")
        .WithDescription("Returns approved questions for exact topic and medium without correct option IDs or explanations.");

        // MVP-09-004: Check source connectivity
        group.MapGet("/status", async (
            XactSourceService service,
            CancellationToken ct) =>
        {
            var health = await service.CheckSourceStatusAsync(ct);
            return Results.Ok(health);
        })
        .RequireAuthorization(AuthorizationPolicies.AdminOnly)
        .Produces<XactSourceHealth>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status401Unauthorized)
        .Produces(StatusCodes.Status403Forbidden)
        .WithSummary("Check source connectivity and content rights health")
        .WithDescription("Admin-only health check verifying external question source rights status and connectivity.");

        return app;
    }
}
