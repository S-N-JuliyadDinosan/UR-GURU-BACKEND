using System.Security.Claims;
using URGuru.Api.Profiles;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Admin;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin")
            .WithTags("Admin")
            .RequireAuthorization(AuthorizationPolicies.AdminOnly);

        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        // MVP-13-001
        group.MapGet("/teachers/pending", (
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            string? stage,
            AdminService service,
            CancellationToken ct) =>
            service.ListPendingTeachersAsync(principal, page, pageSize, stage, ct))
            .Produces<AdminPagedResult<PendingTeacherVerificationItemDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .WithSummary("List pending teacher verifications (MVP-13-001)")
            .WithDescription("Returns a bounded paginated queue of pending teacher applications without exposing full NIC values or private image keys.");

        // MVP-13-002
        group.MapGet("/teachers/{teacherId:guid}/verification", (
            Guid teacherId,
            ClaimsPrincipal principal,
            AdminService service,
            CancellationToken ct) =>
            service.GetTeacherVerificationAsync(teacherId, principal, ct))
            .Produces<TeacherVerificationEvidenceResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get teacher verification evidence (MVP-13-002)")
            .WithDescription("Returns restricted teacher application verification evidence, review history, and protected image paths (never raw storage keys).");

        // MVP-13-003
        group.MapPost("/teachers/{teacherId:guid}/decision", (
            Guid teacherId,
            ClaimsPrincipal principal,
            FinalDecisionRequest request,
            HttpContext httpContext,
            AdminService service,
            CancellationToken ct) =>
            service.DecideTeacherAsync(teacherId, principal, request, httpContext, ct))
            .Accepts<FinalDecisionRequest>("application/json")
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Approve or reject teacher (MVP-13-003)")
            .WithDescription("Delegates to TeacherFinalReviewService to enforce all application, precheck, interview, and self-review rules.");

        // MVP-13-004
        group.MapPatch("/teachers/{teacherId:guid}/publication", (
            Guid teacherId,
            ClaimsPrincipal principal,
            SetPublicationStatusRequest request,
            HttpContext httpContext,
            AdminService service,
            CancellationToken ct) =>
            service.SetTeacherPublicationAsync(teacherId, principal, request, httpContext, ct))
            .Accepts<SetPublicationStatusRequest>("application/json")
            .Produces<TeacherPublicationResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Set teacher publication status (MVP-13-004)")
            .WithDescription("Shows or hides an approved active teacher across public discovery and class/demo visibility.");

        // MVP-13-005
        group.MapPatch("/classes/{classId:guid}/publication", (
            Guid classId,
            ClaimsPrincipal principal,
            SetPublicationStatusRequest request,
            HttpContext httpContext,
            AdminService service,
            CancellationToken ct) =>
            service.SetClassPublicationAsync(classId, principal, request, httpContext, ct))
            .Accepts<SetPublicationStatusRequest>("application/json")
            .Produces<ClassPublicationResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Set class publication status (MVP-13-005)")
            .WithDescription("Shows or hides a compliant class offering without corrupting existing enrollments.");

        // MVP-13-006
        group.MapGet("/demos/pending", (
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            AdminService service,
            CancellationToken ct) =>
            service.ListPendingDemosAsync(principal, page, pageSize, ct))
            .Produces<AdminPagedResult<PendingDemoItemDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .WithSummary("List pending demos (MVP-13-006)")
            .WithDescription("Returns a bounded paginated queue of uploaded demo videos pending moderation.");

        // MVP-13-007
        group.MapPost("/demos/{demoId:guid}/decision", (
            Guid demoId,
            ClaimsPrincipal principal,
            DemoDecisionRequest request,
            HttpContext httpContext,
            AdminService service,
            CancellationToken ct) =>
            service.DecideDemoAsync(demoId, principal, request, httpContext, ct))
            .Accepts<DemoDecisionRequest>("application/json")
            .Produces<DemoDecisionResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Approve or reject demo (MVP-13-007)")
            .WithDescription("Approves or rejects a demo video after upload/processing completion and rights declaration, preventing self-approval.");

        // MVP-13-008
        group.MapPatch("/batches/{batchId:guid}/capacity", (
            Guid batchId,
            ClaimsPrincipal principal,
            AdjustBatchCapacityRequest request,
            HttpContext httpContext,
            AdminService service,
            CancellationToken ct) =>
            service.UpdateBatchCapacityAsync(batchId, principal, request, httpContext, ct))
            .Accepts<AdjustBatchCapacityRequest>("application/json")
            .Produces<BatchCapacityResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Adjust batch capacity (MVP-13-008)")
            .WithDescription("Adjusts batch capacity (1-20) safely under serializable/row-version concurrency, never below confirmed seats.");

        // MVP-13-009
        group.MapPost("/refunds/{refundId:guid}/decision", (
            Guid refundId,
            ClaimsPrincipal principal,
            RefundDecisionRequest request,
            HttpContext httpContext,
            AdminService service,
            CancellationToken ct) =>
            service.DecideRefundAsync(refundId, principal, request, httpContext, ct))
            .Accepts<RefundDecisionRequest>("application/json")
            .Produces<RefundResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Approve or reject manual refund (MVP-13-009)")
            .WithDescription("Records manual approval/rejection of a refund request without executing external bank movement.");

        // MVP-13-010
        group.MapPost("/refunds/{refundId:guid}/record-completion", (
            Guid refundId,
            ClaimsPrincipal principal,
            RecordRefundCompletionRequest request,
            HttpContext httpContext,
            AdminService service,
            CancellationToken ct) =>
            service.RecordRefundCompletionAsync(refundId, principal, request, httpContext, ct))
            .Accepts<RecordRefundCompletionRequest>("application/json")
            .Produces<RefundResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Record completed manual refund (MVP-13-010)")
            .WithDescription("Records external manual refund completion reference, amount, currency, and balanced ledger reversal.");

        // MVP-13-011
        group.MapPost("/payouts", (
            ClaimsPrincipal principal,
            CreateManualPayoutRequest request,
            HttpContext httpContext,
            AdminService service,
            CancellationToken ct) =>
            service.CreateManualPayoutAsync(principal, request, httpContext, ct))
            .Accepts<CreateManualPayoutRequest>("application/json")
            .Produces<ManualPayoutResponse>(StatusCodes.Status201Created)
            .Produces<ManualPayoutResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Record manual teacher payout instruction (MVP-13-011)")
            .WithDescription("Records an idempotent manual payout instruction against eligible unheld unpaid earnings without bank API execution.");

        // MVP-13-012
        group.MapPatch("/users/{userId:guid}/status", (
            Guid userId,
            ClaimsPrincipal principal,
            ChangeUserStatusRequest request,
            HttpContext httpContext,
            AdminService service,
            CancellationToken ct) =>
            service.ChangeUserStatusAsync(userId, principal, request, httpContext, ct))
            .Accepts<ChangeUserStatusRequest>("application/json")
            .Produces<UserStatusResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Suspend or reactivate user account (MVP-13-012)")
            .WithDescription("Suspends or reactivates a user account, revoking active sessions and denying existing tokens immediately on suspension.");

        // Supporting UI Read Endpoints (AdminOnly; separate from MVP-13-001..012)
        group.MapGet("/teachers", (ClaimsPrincipal principal, string? search, string? verificationStatus, bool? isPublished, int? page, int? pageSize, AdminReadService service, CancellationToken ct) =>
            service.ListTeachersAsync(principal, search, verificationStatus, isPublished, page, pageSize, ct))
            .Produces<AdminPagedResult<AdminTeacherDirectoryItemDto>>(200).Produces(401).Produces(403)
            .WithSummary("Supporting UI read: teacher directory");

        group.MapGet("/teachers/{teacherId:guid}", (Guid teacherId, ClaimsPrincipal principal, AdminReadService service, CancellationToken ct) =>
            service.GetTeacherDetailAsync(teacherId, principal, ct))
            .Produces<AdminTeacherDetailResponse>(200).Produces(401).Produces(403).Produces(404)
            .WithSummary("Supporting UI read: teacher detail");

        group.MapGet("/classes", (ClaimsPrincipal principal, string? search, Guid? teacherId, string? status, int? grade, string? medium, int? page, int? pageSize, AdminReadService service, CancellationToken ct) =>
            service.ListClassesAsync(principal, search, teacherId, status, grade, medium, page, pageSize, ct))
            .Produces<AdminPagedResult<AdminClassListItemDto>>(200).Produces(401).Produces(403)
            .WithSummary("Supporting UI read: class offerings directory");

        group.MapGet("/classes/{classId:guid}", (Guid classId, ClaimsPrincipal principal, AdminReadService service, CancellationToken ct) =>
            service.GetClassDetailAsync(classId, principal, ct))
            .Produces<AdminClassDetailResponse>(200).Produces(401).Produces(403).Produces(404)
            .WithSummary("Supporting UI read: class offering & batch capacities detail");

        group.MapGet("/demos/{demoId:guid}", (Guid demoId, ClaimsPrincipal principal, AdminReadService service, CancellationToken ct) =>
            service.GetDemoDetailAsync(demoId, principal, ct))
            .Produces<AdminDemoDetailResponse>(200).Produces(401).Produces(403).Produces(404)
            .WithSummary("Supporting UI read: demo review detail");

        group.MapGet("/demos/{demoId:guid}/stream", (Guid demoId, ClaimsPrincipal principal, AdminReadService service, CancellationToken ct) =>
            service.StreamDemoAsync(demoId, principal, ct))
            .Produces(200).Produces(401).Produces(403).Produces(404).ProducesProblem(503)
            .WithSummary("Supporting UI read: protected admin demo video stream");

        group.MapGet("/refunds", (ClaimsPrincipal principal, string? status, int? page, int? pageSize, AdminReadService service, CancellationToken ct) =>
            service.ListRefundsAsync(principal, status, page, pageSize, ct))
            .Produces<AdminPagedResult<AdminRefundListItemDto>>(200).Produces(401).Produces(403)
            .WithSummary("Supporting UI read: refund queue");

        group.MapGet("/refunds/{refundId:guid}", (Guid refundId, ClaimsPrincipal principal, AdminReadService service, CancellationToken ct) =>
            service.GetRefundDetailAsync(refundId, principal, ct))
            .Produces<AdminRefundDetailResponse>(200).Produces(401).Produces(403).Produces(404)
            .WithSummary("Supporting UI read: refund case detail");

        group.MapGet("/payouts", (ClaimsPrincipal principal, Guid? teacherId, int? page, int? pageSize, AdminReadService service, CancellationToken ct) =>
            service.ListPayoutsAsync(principal, teacherId, page, pageSize, ct))
            .Produces<AdminPagedResult<AdminPayoutListItemDto>>(200).Produces(401).Produces(403)
            .WithSummary("Supporting UI read: payout instructions list");

        group.MapGet("/payouts/{payoutId:guid}", (Guid payoutId, ClaimsPrincipal principal, AdminReadService service, CancellationToken ct) =>
            service.GetPayoutDetailAsync(payoutId, principal, ct))
            .Produces<AdminPayoutListItemDto>(200).Produces(401).Produces(403).Produces(404)
            .WithSummary("Supporting UI read: payout instruction detail");

        group.MapGet("/teachers/{teacherId:guid}/payout-eligibility", (Guid teacherId, ClaimsPrincipal principal, AdminReadService service, CancellationToken ct) =>
            service.GetTeacherPayoutEligibilityAsync(teacherId, principal, ct))
            .Produces<AdminTeacherPayoutEligibilityResponse>(200).Produces(401).Produces(403).Produces(404)
            .WithSummary("Supporting UI read: teacher payout eligibility");

        group.MapGet("/users", (ClaimsPrincipal principal, string? search, string? role, bool? isActive, int? page, int? pageSize, AdminReadService service, CancellationToken ct) =>
            service.ListUsersAsync(principal, search, role, isActive, page, pageSize, ct))
            .Produces<AdminPagedResult<AdminUserListItemDto>>(200).Produces(401).Produces(403)
            .WithSummary("Supporting UI read: user directory");

        group.MapGet("/users/{userId:guid}", (Guid userId, ClaimsPrincipal principal, AdminReadService service, CancellationToken ct) =>
            service.GetUserDetailAsync(userId, principal, ct))
            .Produces<AdminUserDetailResponse>(200).Produces(401).Produces(403).Produces(404)
            .WithSummary("Supporting UI read: user account detail");

        group.MapGet("/audit-logs", (ClaimsPrincipal principal, Guid? actorUserId, string? entityType, string? actionType, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, int? page, int? pageSize, AdminReadService service, CancellationToken ct) =>
            service.ListAuditLogsAsync(principal, actorUserId, entityType, actionType, fromUtc, toUtc, page, pageSize, ct))
            .Produces<AdminPagedResult<AdminAuditLogItemDto>>(200).Produces(401).Produces(403)
            .WithSummary("Supporting UI read: audit activity log");

        group.MapGet("/audit-logs/{auditLogId:guid}", (Guid auditLogId, ClaimsPrincipal principal, AdminReadService service, CancellationToken ct) =>
            service.GetAuditLogDetailAsync(auditLogId, principal, ct))
            .Produces<AdminAuditLogDetailResponse>(200).Produces(401).Produces(403).Produces(404)
            .WithSummary("Supporting UI read: audit log detail");

        return app;
    }
}
