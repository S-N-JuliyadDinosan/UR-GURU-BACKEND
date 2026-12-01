using System.Security.Claims;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Support;

public static class SupportEndpoints
{
    public static IEndpointRouteBuilder MapSupportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1").WithTags("Support Safety")
            .RequireAuthorization(AuthorizationPolicies.ActiveUser);
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });
        group.MapPost("/support/cases", (ClaimsPrincipal user, CreateSupportCaseRequest request,
            SupportService service, CancellationToken ct) => service.CreateAsync(user, request, ct))
            .Produces<SupportCaseResponse>(201).ProducesProblem(400).WithSummary("Submit support or safeguarding case");
        group.MapGet("/support/me/cases", (ClaimsPrincipal user, int? page, int? pageSize,
            string? status, string? caseType, string? priority, SupportService service, CancellationToken ct) =>
            service.ListAsync(user, false, page, pageSize, status, caseType, priority, ct))
            .Produces<SupportPage<SupportCaseResponse>>().ProducesProblem(400).WithSummary("List my submitted cases");
        group.MapGet("/admin/support/cases", (ClaimsPrincipal user, int? page, int? pageSize,
            string? status, string? caseType, string? priority, SupportService service, CancellationToken ct) =>
            service.ListAsync(user, true, page, pageSize, status, caseType, priority, ct))
            .RequireAuthorization(AuthorizationPolicies.AdminOnly)
            .Produces<SupportPage<AdminSupportCaseResponse>>().ProducesProblem(400).WithSummary("List admin support cases");
        group.MapPatch("/admin/support/cases/{caseId:guid}", (Guid caseId, ClaimsPrincipal user,
            UpdateSupportCaseRequest request, SupportService service, CancellationToken ct) => service.UpdateAsync(caseId, user, request, ct))
            .RequireAuthorization(AuthorizationPolicies.AdminOnly)
            .Produces<AdminSupportCaseResponse>().ProducesProblem(400).Produces(404).ProducesProblem(409)
            .WithSummary("Review, escalate or resolve a support case");
        return app;
    }
}
