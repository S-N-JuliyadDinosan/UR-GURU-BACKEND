using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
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

        // MVP-09-001: List external past papers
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
        .WithSummary("Browse last-five-year papers sourced from Exam Munnodi")
        .WithDescription("Browse Sri Lankan G.C.E. A/L past papers (2021-2025) across eligible subjects and mediums.");

        // MVP-09-002: List source topics
        group.MapGet("/topics", async (
            string? subject,
            XactSourceService service,
            CancellationToken ct) =>
        {
            var topics = await service.GetTopicsAsync(subject, ct);
            return Results.Ok(topics);
        })
        .RequireAuthorization(AuthorizationPolicies.ActiveUser)
        .Produces<IReadOnlyList<XactTopicSummary>>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status401Unauthorized)
        .WithSummary("Expose provided subject/year/topic metadata")
        .WithDescription("List available syllabus topics with question counts from the external question bank.");

        // MVP-09-003: Get eligible question previews
        group.MapGet("/questions", async (
            string? topicId,
            int? limit,
            XactSourceService service,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(topicId))
            {
                return Results.BadRequest(new { error = "topicId query parameter is required." });
            }

            var questions = await service.GetQuestionPreviewsAsync(topicId, limit, ct);
            return Results.Ok(questions);
        })
        .RequireAuthorization(AuthorizationPolicies.ActiveUser)
        .Produces<IReadOnlyList<XactQuestionPreview>>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status401Unauthorized)
        .WithSummary("Normalize external questions; never leak answer keys pre-submit")
        .WithDescription("Preview eligible questions for topic without exposing answer keys, correct options, or explanations.");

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
        .WithDescription("Admin-only health check verifying Exam Munnodi integration status and content permission metadata.");

        return app;
    }
}
