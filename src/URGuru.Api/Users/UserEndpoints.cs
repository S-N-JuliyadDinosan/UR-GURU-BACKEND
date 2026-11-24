using System.Security.Claims;

namespace URGuru.Api.Users;

public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/users");

        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        group.MapGet("/me", (ClaimsPrincipal principal, UserService service, CancellationToken ct) =>
            service.GetCurrentUser(principal, ct))
            .RequireAuthorization()
            .Produces<CurrentUserResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .WithSummary("Get current user account details")
            .WithDescription("Retrieves the authenticated user's account details and role-specific profile information.");

        return app;
    }
}
