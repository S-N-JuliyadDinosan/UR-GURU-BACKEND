using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Classes;

public static class ClassEndpoints
{
    public static IEndpointRouteBuilder MapClassEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/teacher/classes").WithTags("Classes");

        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        group.MapPost("", (
            ClaimsPrincipal principal,
            CreateClassOfferingRequest request,
            ClassService service,
            CancellationToken ct) =>
            service.CreateClassOfferingAsync(principal, request, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<CreateClassOfferingRequest>("application/json")
            .Produces<ClassOfferingResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Create class offering")
            .WithDescription("Creates a new class offering in Draft status for the authenticated teacher. Draft classes are kept out of public discovery.");

        group.MapGet("", (
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            string? status,
            ClassService service,
            CancellationToken ct) =>
            service.GetTeacherClassesAsync(principal, page, pageSize, status, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Produces<PagedResult<ClassOfferingResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List my class offerings")
            .WithDescription("Returns a bounded paged list of class offerings owned by the authenticated teacher, ordered newest first with ID tie-breaker.");

        group.MapPatch("/{classId:guid}", (
            Guid classId,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            ClassService service,
            CancellationToken ct) =>
            service.UpdateClassOfferingAsync(classId, principal, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<UpdateClassOfferingRequest>("application/json")
            .Produces<ClassOfferingResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Edit my class offering")
            .WithDescription("Partially updates an owned Draft class offering. Omitted fields remain unchanged. Published or Archived classes cannot be modified directly.");

        group.MapGet("/{classId:guid}/batches", (
            Guid classId,
            ClaimsPrincipal principal,
            ClassService service,
            CancellationToken ct) =>
            service.GetTeacherClassBatchesAsync(classId, principal, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Produces<IReadOnlyList<ClassBatchResponse>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List my class batches")
            .WithDescription("Returns all batches (including Draft/Scheduled/Ongoing) for an owned class offering.");

        group.MapPost("/{classId:guid}/batches", (
            Guid classId,
            ClaimsPrincipal principal,
            CreateClassBatchRequest request,
            ClassService service,
            CancellationToken ct) =>
            service.CreateClassBatchAsync(classId, principal, request, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<CreateClassBatchRequest>("application/json")
            .Produces<ClassBatchResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Create batch")
            .WithDescription("Creates a new batch with schedules for a teacher's class offering. Admin-enforced capacity is between 1 and 20.");

        var batchesGroup = app.MapGroup("/api/v1/teacher/batches").WithTags("Batches");

        batchesGroup.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        batchesGroup.MapPatch("/{batchId:guid}", (
            Guid batchId,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            ClassService service,
            CancellationToken ct) =>
            service.UpdateClassBatchAsync(batchId, principal, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<UpdateClassBatchRequest>("application/json")
            .Produces<ClassBatchResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Update batch / cancel")
            .WithDescription("Partially updates a teacher's batch. Supports updating name, capacity, dates, schedules, or cancelling the batch.");

        batchesGroup.MapGet("/{batchId:guid}/students", (
            Guid batchId,
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            string? status,
            ClassService service,
            CancellationToken ct) =>
            service.GetBatchStudentsAsync(batchId, principal, page, pageSize, status, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Produces<PagedResult<TeacherBatchStudentDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List students in my batch")
            .WithDescription("Returns a bounded paged list of enrolled students in the teacher's batch. Strictly respects student data privacy.");

        batchesGroup.MapPost("/{batchId:guid}/reschedule", (
            Guid batchId,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            ClassService service,
            CancellationToken ct) =>
            service.RescheduleClassBatchAsync(batchId, principal, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.ApprovedTeacher)
            .Accepts<RescheduleBatchRequest>("application/json")
            .Produces<RescheduleBatchResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Reschedule batch")
            .WithDescription("Reschedules batch schedules and dates. Adjusts future live sessions, sends durable student notifications, logs audit evidence, and reconciles teaching hours without altering financial snapshots.");

        var publicClassesGroup = app.MapGroup("/api/v1/classes").WithTags("Classes");

        publicClassesGroup.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        publicClassesGroup.MapGet("", (
            int? page,
            int? pageSize,
            int? grade,
            string? medium,
            Guid? subjectId,
            string? search,
            ClassService service,
            CancellationToken ct) =>
            service.GetPublicClassesAsync(page, pageSize, grade, medium, subjectId, search, ct))
            .AllowAnonymous()
            .Produces<PagedResult<PublicClassOfferingResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithSummary("Browse published classes")
            .WithDescription("Returns a bounded paged list of published classes belonging to approved, active, non-suspended teachers.");

        publicClassesGroup.MapGet("/{classId:guid}", (
            Guid classId,
            ClassService service,
            CancellationToken ct) =>
            service.GetPublicClassByIdAsync(classId, ct))
            .AllowAnonymous()
            .Produces<PublicClassOfferingDetailResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get class details")
            .WithDescription("Returns public details for a published class belonging to an approved, active, non-suspended teacher.");

        publicClassesGroup.MapGet("/{classId:guid}/batches", (
            Guid classId,
            ClassService service,
            CancellationToken ct) =>
            service.GetPublicClassBatchesAsync(classId, ct))
            .AllowAnonymous()
            .Produces<IReadOnlyList<PublicClassBatchResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List class batches and availability")
            .WithDescription("Returns publicly available batches and calculated seat availability for a published class.");

        var publicBatchesGroup = app.MapGroup("/api/v1/batches").WithTags("Batches");

        publicBatchesGroup.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        publicBatchesGroup.MapGet("/{batchId:guid}", (
            Guid batchId,
            ClassService service,
            CancellationToken ct) =>
            service.GetPublicBatchByIdAsync(batchId, ct))
            .AllowAnonymous()
            .Produces<PublicBatchDetailResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get batch and calculated fee")
            .WithDescription("Returns public batch details, seat availability, and authoritative server-calculated pricing breakdown.");

        var studentEnrollmentsGroup = app.MapGroup("/api/v1/students/me/enrollments").WithTags("Enrollments");

        studentEnrollmentsGroup.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        studentEnrollmentsGroup.MapGet("", (
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            string? status,
            ClassService service,
            CancellationToken ct) =>
            service.GetMyEnrollmentsAsync(principal, page, pageSize, status, ct))
            .RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Produces<PagedResult<StudentEnrollmentResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List my enrollments")
            .WithDescription("Returns a bounded paginated list of the authenticated student's enrollments with class, batch, and access entitlement status.");

        return app;
    }
}
