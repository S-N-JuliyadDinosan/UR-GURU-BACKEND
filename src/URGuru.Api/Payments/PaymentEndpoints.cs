using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Payments;

public static class PaymentEndpoints
{
    private static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1")
            .WithTags("Payments");

        api.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        // MVP-07-001
        api.MapPost("/checkout/orders", (
            ClaimsPrincipal principal,
            CreateCheckoutOrderRequest request,
            HttpContext httpContext,
            PaymentService service,
            CancellationToken ct) =>
            service.CreateCheckoutOrderAsync(principal, request, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Accepts<CreateCheckoutOrderRequest>("application/json")
            .Produces<CheckoutOrderDetailResponse>(StatusCodes.Status201Created)
            .Produces<CheckoutOrderDetailResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("Create checkout order with server-calculated price snapshot and expiring seat reservation (MVP-07-001)");

        // MVP-07-002
        api.MapGet("/checkout/orders/{orderId:guid}", (
            Guid orderId,
            ClaimsPrincipal principal,
            PaymentService service,
            CancellationToken ct) =>
            service.GetCheckoutOrderAsync(orderId, principal, ct))
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<CheckoutOrderDetailResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get checkout order details for authorized owner (MVP-07-002)");

        // MVP-07-003
        api.MapPost("/payments/{orderId:guid}/initiate", async (
            Guid orderId,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            PaymentService service,
            CancellationToken ct) =>
        {
            InitiatePaymentRequest? request = null;
            if (httpContext.Request.ContentLength is > 0 || httpContext.Request.HasJsonContentType())
            {
                try
                {
                    using var reader = new StreamReader(httpContext.Request.Body);
                    var raw = await reader.ReadToEndAsync(ct);
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        request = JsonSerializer.Deserialize<InitiatePaymentRequest>(raw, WebJsonOptions);
                    }
                }
                catch (JsonException)
                {
                    return Results.Problem(statusCode: StatusCodes.Status400BadRequest, detail: "Invalid JSON request body.");
                }
            }

            return await service.InitiatePaymentAsync(orderId, principal, request, httpContext, ct);
        })
        .RequireAuthorization(AuthorizationPolicies.StudentOnly)
        .Produces<PaymentInitiationResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status401Unauthorized)
        .Produces(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
        .WithSummary("Initiate PayHere Hosted Checkout session using stored order amount (MVP-07-003)");

        api.MapPost("/payments/{orderId:guid}/simulate", (
            Guid orderId,
            ClaimsPrincipal principal,
            HttpContext httpContext,
            PaymentService service,
            CancellationToken ct) =>
            service.SimulateLocalPaymentAsync(orderId, principal, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Produces<PaymentStatusResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Simulate a successful local demo payment in Development when explicitly enabled");

        // MVP-07-004
        api.MapPost("/payments/gateway/webhook", (
            HttpContext httpContext,
            PaymentService service,
            CancellationToken ct) =>
            service.ProcessGatewayWebhookAsync(httpContext, ct))
            .AllowAnonymous()
            .DisableAntiforgery()
            .Accepts<IFormCollection>("application/x-www-form-urlencoded")
            .Produces<PaymentWebhookAckResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("Receive and verify PayHere payment notification idempotently (MVP-07-004)");

        // MVP-07-005
        api.MapGet("/payments/{paymentId:guid}/status", (
            Guid paymentId,
            ClaimsPrincipal principal,
            PaymentService service,
            CancellationToken ct) =>
            service.GetPaymentStatusAsync(paymentId, principal, ct))
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<PaymentStatusResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get authoritative backend payment status for owner or admin (MVP-07-005)");

        // MVP-07-006
        api.MapGet("/students/me/payments", (
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            string? status,
            PaymentService service,
            CancellationToken ct) =>
            service.ListMyPaymentsAsync(principal, page, pageSize, status, ct))
            .RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Produces<PaymentsPagedResult<StudentPaymentHistoryItemDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List student's own payment and order history (MVP-07-006)");

        // MVP-07-007
        api.MapGet("/payments/{paymentId:guid}/receipt", (
            Guid paymentId,
            ClaimsPrincipal principal,
            PaymentService service,
            CancellationToken ct) =>
            service.GetPaymentReceiptAsync(paymentId, principal, ct))
            .RequireAuthorization(AuthorizationPolicies.ActiveUser)
            .Produces<PaymentReceiptResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Get transaction receipt DTO for owner or admin (MVP-07-007)");

        // MVP-07-008
        api.MapPost("/refunds", (
            ClaimsPrincipal principal,
            CreateStudentRefundRequest request,
            HttpContext httpContext,
            PaymentService service,
            CancellationToken ct) =>
            service.CreateStudentRefundAsync(principal, request, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Accepts<CreateStudentRefundRequest>("application/json")
            .Produces<StudentRefundItemResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithSummary("Student requests manual full refund against an owned paid transaction (MVP-07-008)");

        // MVP-07-009
        api.MapGet("/students/me/refunds", (
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            string? status,
            PaymentService service,
            CancellationToken ct) =>
            service.ListMyRefundsAsync(principal, page, pageSize, status, ct))
            .RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Produces<PaymentsPagedResult<StudentRefundItemResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List student's own manual refund requests and statuses (MVP-07-009)");

        // MVP-07-010
        api.MapGet("/teacher/me/earnings", (
            ClaimsPrincipal principal,
            PaymentService service,
            CancellationToken ct) =>
            service.GetMyTeacherEarningsAsync(principal, ct))
            .RequireAuthorization(AuthorizationPolicies.TeacherOnly)
            .Produces<TeacherEarningsSummaryResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get teacher earnings summary from verified paid activity and configured commission rules (MVP-07-010)");

        // MVP-07-011
        api.MapGet("/teacher/me/payouts", (
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            string? status,
            PaymentService service,
            CancellationToken ct) =>
            service.ListMyTeacherPayoutsAsync(principal, page, pageSize, status, ct))
            .RequireAuthorization(AuthorizationPolicies.TeacherOnly)
            .Produces<PaymentsPagedResult<TeacherPayoutHistoryItemDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("List teacher manual payout status and bank reference history (MVP-07-011)");

        // MVP-07-012
        api.MapGet("/admin/finance/summary", (
            ClaimsPrincipal principal,
            PaymentService service,
            CancellationToken ct) =>
            service.GetAdminFinanceSummaryAsync(principal, ct))
            .RequireAuthorization(AuthorizationPolicies.AdminOnly)
            .Produces<AdminFinanceSummaryResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .WithSummary("Get admin finance summary separating GMV from recognized platform revenue (MVP-07-012)");

        // MVP-07-013
        api.MapGet("/admin/finance/ledger", (
            ClaimsPrincipal principal,
            int? page,
            int? pageSize,
            string? accountCode,
            string? sourceType,
            Guid? sourceId,
            Guid? transactionGroupId,
            Guid? orderId,
            string? entryType,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtc,
            PaymentService service,
            CancellationToken ct) =>
            service.GetAdminFinanceLedgerAsync(
                principal, page, pageSize, accountCode, sourceType, sourceId,
                transactionGroupId, orderId, entryType, fromUtc, toUtc, ct))
            .RequireAuthorization(AuthorizationPolicies.AdminOnly)
            .Produces<AdminFinanceLedgerPageResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .WithSummary("Read immutable financial ledger postings with reconciliation filters (MVP-07-013)");

        return app;
    }
}
