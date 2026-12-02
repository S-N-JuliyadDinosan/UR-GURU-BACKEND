using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Xact;

public static class XactExamsEndpoints
{
    public static IEndpointRouteBuilder MapXactExamsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/xact")
            .WithTags("XACT Exams")
            .RequireAuthorization(AuthorizationPolicies.StudentOnly);

        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        group.MapGet("/availability", (
            ClaimsPrincipal principal,
            Guid? subjectId,
            string? medium,
            XactExamsService service,
            CancellationToken ct) =>
            service.GetAvailabilityAsync(principal, subjectId, medium, ct))
            .Produces<XactAvailabilityResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get XACT student availability, approved policy presets, papers, and topics");

        // MVP-10-001
        group.MapPost("/exams", (
            ClaimsPrincipal principal,
            CreateXactExamRequest request,
            XactExamsService service,
            CancellationToken ct) =>
            service.CreateExamAsync(principal, request, ct))
            .Accepts<CreateXactExamRequest>("application/json")
            .Produces<XactExamSummaryResponse>(StatusCodes.Status201Created)
            .Produces<XactExamSummaryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("Create an eligible XACT past-paper practice or configurable mock exam");

        // MVP-10-002
        group.MapGet("/exams/{examId:guid}", (
            Guid examId,
            ClaimsPrincipal principal,
            XactExamsService service,
            CancellationToken ct) =>
            service.GetExamQuestionsAsync(examId, principal, ct))
            .Produces<XactExamDetailResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get exam questions for authorized owner without answer keys");

        // MVP-10-003
        group.MapPost("/exams/{examId:guid}/attempts", (
            Guid examId,
            ClaimsPrincipal principal,
            XactExamsService service,
            CancellationToken ct) =>
            service.StartOrResumeAttemptAsync(examId, principal, ct))
            .Produces<XactAttemptStateResponse>(StatusCodes.Status201Created)
            .Produces<XactAttemptStateResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Idempotently start or resume an exam attempt with server deadline");

        // MVP-10-004
        group.MapGet("/attempts/{attemptId:guid}", (
            Guid attemptId,
            ClaimsPrincipal principal,
            XactExamsService service,
            CancellationToken ct) =>
            service.GetAttemptStateAsync(attemptId, principal, ct))
            .Produces<XactAttemptStateResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get active attempt state, server time, deadline, and saved answers");

        // MVP-10-005
        group.MapPut("/attempts/{attemptId:guid}/answers/{questionId:guid}", (
            Guid attemptId,
            Guid questionId,
            ClaimsPrincipal principal,
            SaveXactAnswerRequest request,
            XactExamsService service,
            CancellationToken ct) =>
            service.SaveAnswerAsync(attemptId, questionId, principal, request, ct))
            .Accepts<SaveXactAnswerRequest>("application/json")
            .Produces<XactSaveAnswerResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Durable, retry-safe answer autosave before deadline");

        // MVP-10-006
        group.MapPost("/attempts/{attemptId:guid}/submit", (
            Guid attemptId,
            ClaimsPrincipal principal,
            XactExamsService service,
            CancellationToken ct) =>
            service.SubmitAttemptAsync(attemptId, principal, ct))
            .Produces<XactAttemptResultResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Finalize attempt once and compute authoritative server score");

        // MVP-10-007
        group.MapGet("/attempts/{attemptId:guid}/result", (
            Guid attemptId,
            ClaimsPrincipal principal,
            XactExamsService service,
            CancellationToken ct) =>
            service.GetAttemptResultAsync(attemptId, principal, ct))
            .Produces<XactAttemptResultResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Get authorized final result and policy-allowed explanations");

        // MVP-10-008
        group.MapGet("/me/attempts", (
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            string? status,
            Guid? subjectId,
            XactExamsService service,
            CancellationToken ct) =>
            service.ListMyAttemptsAsync(principal, page, pageSize, status, subjectId, ct))
            .Produces<XactPagedResult<XactAttemptHistoryItemResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List authenticated student's XACT attempt history");

        return app;
    }
}
