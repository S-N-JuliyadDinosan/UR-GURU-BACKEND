using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Profiles;

public static class StudentProfileEndpoints
{
    public static IEndpointRouteBuilder MapStudentProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/students");

        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        group.MapPatch("/me/profile", (
            ClaimsPrincipal principal,
            HttpContext httpContext,
            StudentProfileService service,
            CancellationToken ct) =>
            service.UpdateStudentProfile(principal, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.StudentOnly)
            .Accepts<UpdateStudentProfileRequest>("application/json")
            .Produces<StudentProfileResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .WithSummary("Update current student profile")
            .WithDescription("Allows an authenticated student to partially update their own profile fields (grade, medium, streamId, school, district).");

        return app;
    }
}
