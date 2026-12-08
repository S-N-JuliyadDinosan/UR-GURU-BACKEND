using System;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Community;

public static class CommunityEndpoints
{
    public const string StudentOrTeacherPolicy = "StudentOrTeacher";
    public const string PostCreateRateLimitPolicy = "community-post-create";

    public static IEndpointRouteBuilder MapCommunityEndpoints(this IEndpointRouteBuilder app)
    {
        var communityGroup = app.MapGroup("/api/v1/community").WithTags("Community");

        communityGroup.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        // MVP-15-001: List discussion posts (optional streamId and/or subjectId)
        communityGroup.MapGet("/posts", (
            Guid? streamId,
            Guid? subjectId,
            int? page,
            int? pageSize,
            CommunityService service,
            CancellationToken ct) =>
            service.GetPostsAsync(streamId, subjectId, page, pageSize, ct))
            .RequireAuthorization(StudentOrTeacherPolicy)
            .Produces<CommunityPagedResult<ForumPostSummaryResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List discussion posts")
            .WithDescription("Returns a bounded paged list of active discussion posts across all eligible subjects or filtered by active streamId and/or subjectId.");

        // Active streams and subject mappings for forum filter dropdowns
        communityGroup.MapGet("/filters", (
            CommunityService service,
            CancellationToken ct) =>
            service.GetFilterOptionsAsync(ct))
            .RequireAuthorization(StudentOrTeacherPolicy)
            .Produces<ForumFilterOptionsResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .WithSummary("List forum stream and subject filter options")
            .WithDescription("Returns active A/L streams and active subjects with their stream mappings for forum filtering.");

        // MVP-15-002: Create post / question
        communityGroup.MapPost("/posts", (
            ClaimsPrincipal principal,
            CreateForumPostRequest request,
            CommunityService service,
            CancellationToken ct) =>
            service.CreatePostAsync(principal, request, ct))
            .RequireAuthorization(StudentOrTeacherPolicy)
            .RequireRateLimiting(PostCreateRateLimitPolicy)
            .Accepts<CreateForumPostRequest>("application/json")
            .Produces<ForumPostSummaryResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status429TooManyRequests)
            .WithSummary("Create post / question")
            .WithDescription("Creates a new subject discussion post for authenticated student or teacher with rate limiting.");

        // MVP-15-003: List comments
        communityGroup.MapGet("/posts/{postId:guid}/comments", (
            Guid postId,
            int? page,
            int? pageSize,
            CommunityService service,
            CancellationToken ct) =>
            service.GetCommentsAsync(postId, page, pageSize, ct))
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<CommunityPagedResult<ForumCommentResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List comments")
            .WithDescription("Returns active comments and nested replies for an active post with safe author attribution.");

        // MVP-15-004: Add comment / teacher answer
        communityGroup.MapPost("/posts/{postId:guid}/comments", (
            Guid postId,
            ClaimsPrincipal principal,
            CreateForumCommentRequest request,
            CommunityService service,
            CancellationToken ct) =>
            service.CreateCommentAsync(postId, principal, request, ct))
            .RequireAuthorization(StudentOrTeacherPolicy)
            .Accepts<CreateForumCommentRequest>("application/json")
            .Produces<ForumCommentResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Add comment / teacher answer")
            .WithDescription("Adds an authorized comment or reply to an active post with safe author attribution.");

        // MVP-15-005: Report content
        communityGroup.MapPost("/reports", (
            ClaimsPrincipal principal,
            CreateForumReportRequest request,
            CommunityService service,
            CancellationToken ct) =>
            service.ReportContentAsync(principal, request, ct))
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Accepts<CreateForumReportRequest>("application/json")
            .Produces<ForumReportResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Report content")
            .WithDescription("Submits a moderation report for a forum post or comment with duplicate protection.");

        var adminCommunityGroup = app.MapGroup("/api/v1/admin/community").WithTags("Admin Community");

        adminCommunityGroup.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        // MVP-15-006: Hide or remove forum content
        adminCommunityGroup.MapGet("/reports", (
            string? status,
            int? page,
            int? pageSize,
            CommunityService service,
            CancellationToken ct) =>
            service.GetReportsAsync(status, page, pageSize, ct))
            .RequireAuthorization(AuthorizationPolicies.AdminOnly)
            .Produces<CommunityPagedResult<AdminCommunityReportResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .WithSummary("List community content reports")
            .WithDescription("Admin-only endpoint to list reported forum posts and comments for moderation review.");

        adminCommunityGroup.MapPatch("/content/{contentId:guid}/status", (
            Guid contentId,
            string? contentType,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            UpdateContentStatusRequest request,
            CommunityService service,
            CancellationToken ct) =>
            service.ModerateContentStatusAsync(contentId, contentType, principal, httpContext, request, ct))
            .RequireAuthorization(AuthorizationPolicies.AdminOnly)
            .Accepts<UpdateContentStatusRequest>("application/json")
            .Produces<ModerateContentResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Hide or remove forum content")
            .WithDescription("Admin-only endpoint to moderate forum content to Hidden or Deleted status, resolving matching reports and recording audit logs.");

        return app;
    }
}
