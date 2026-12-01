using System;
using System.Security.Claims;
using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Xact;

public static class XactTeacherEndpoints
{
    public static IEndpointRouteBuilder MapXactTeacherEndpoints(this IEndpointRouteBuilder app)
    {
        var teacherGroup = app.MapGroup("/api/v1/xact/teacher")
            .WithTags("XACT Teacher")
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher);

        teacherGroup.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        // MVP-11-001: Create teacher MCQ paper
        teacherGroup.MapPost("/papers", (
            ClaimsPrincipal user,
            CreateTeacherPaperRequest request,
            XactTeacherService service,
            CancellationToken ct) => service.CreatePaperAsync(user, request, ct))
            .Accepts<CreateTeacherPaperRequest>("application/json")
            .Produces<TeacherPaperDetailResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Create teacher MCQ paper")
            .WithDescription("Creates a teacher-authored MCQ paper using permitted external question references without exposing answer keys.");

        // MVP-11-002: List my teacher papers
        teacherGroup.MapGet("/papers", (
            ClaimsPrincipal user,
            Guid? subjectId,
            string? status,
            int? page,
            int? pageSize,
            XactTeacherService service,
            CancellationToken ct) => service.ListPapersAsync(user, subjectId, status, page, pageSize, ct))
            .Produces<XactPagedResult<TeacherPaperSummaryResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .WithSummary("List my teacher papers")
            .WithDescription("Returns a paginated list of XACT MCQ papers owned by the authenticated approved teacher.");

        // MVP-11-003: View teacher paper
        teacherGroup.MapGet("/papers/{paperId:guid}", (
            Guid paperId,
            ClaimsPrincipal user,
            XactTeacherService service,
            CancellationToken ct) => service.GetPaperAsync(paperId, user, ct))
            .Produces<TeacherPaperDetailResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .WithSummary("View teacher paper")
            .WithDescription("Returns owner-only paper details and ordered external question references without leaking answer keys.");

        // MVP-11-004: Assign paper
        teacherGroup.MapPost("/papers/{paperId:guid}/assign", (
            Guid paperId,
            ClaimsPrincipal user,
            AssignTeacherPaperRequest request,
            XactTeacherService service,
            CancellationToken ct) => service.AssignPaperAsync(paperId, user, request, ct))
            .Accepts<AssignTeacherPaperRequest>("application/json")
            .Produces<TeacherAssignmentResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Assign paper to eligible enrolled students")
            .WithDescription("Assigns a published teacher paper to eligible enrolled students (by batch and/or explicit student list), preventing duplicates.");

        // MVP-11-006: Get students assignment results
        teacherGroup.MapGet("/assignments/{assignmentId:guid}/results", (
            Guid assignmentId,
            ClaimsPrincipal user,
            XactTeacherService service,
            CancellationToken ct) => service.GetAssignmentResultsAsync(assignmentId, user, ct))
            .Produces<TeacherAssignmentResultsResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .WithSummary("Get students assignment results")
            .WithDescription("Returns attempt status and scored results strictly for students assigned under the teacher's assignment.");

        // MVP-11-005: List assigned papers (Student)
        var studentGroup = app.MapGroup("/api/v1/xact/me")
            .WithTags("XACT Teacher")
            .RequireAuthorization(AuthorizationPolicies.StudentOnly);

        studentGroup.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        studentGroup.MapGet("/assignments", (
            ClaimsPrincipal user,
            string? status,
            bool? completed,
            int? page,
            int? pageSize,
            XactTeacherService service,
            CancellationToken ct) => service.ListMyAssignmentsAsync(user, status, completed, page, pageSize, ct))
            .Produces<XactPagedResult<StudentAssignmentResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List assigned papers")
            .WithDescription("Returns XACT papers assigned to the authenticated student without leaking answer keys or explanations.");

        return app;
    }
}
