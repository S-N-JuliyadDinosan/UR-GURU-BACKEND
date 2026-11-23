using System.Security.Claims;
using URGuru.Api.Infrastructure.Evidence;

namespace URGuru.Api.Endpoints;

public static class PrivateEvidenceEndpoints
{
    public static IEndpointRouteBuilder MapPrivateEvidenceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/private-uploads/{uploadId:guid}", Upload)
            .RequireAuthorization().WithTags("Private evidence")
            .WithSummary("Upload a private verification document using an upload ticket");
        app.MapGet("/api/v1/private-evidence/{uploadId:guid}", Download)
            .RequireAuthorization("Admin").WithTags("Private evidence")
            .WithSummary("Download protected verification evidence after MFA step-up");
        return app;
    }

    private static async Task<IResult> Upload(Guid uploadId, HttpRequest request,
        ClaimsPrincipal principal, PrivateEvidenceStore store, CancellationToken cancellationToken)
    {
        var userId = IdentityEndpoints.UserId(principal);
        if (userId is null) return Results.Unauthorized();
        var purpose = request.Headers["X-Upload-Purpose"].ToString();
        if (purpose is not ("TeacherVerification" or "IdentityCheck")) return Results.BadRequest();
        var success = await store.StoreAsync(uploadId, userId.Value, purpose,
            request.Headers["X-Upload-Ticket"], request.ContentType, request.Body, cancellationToken);
        return success ? Results.NoContent() : Results.BadRequest(new { error = "Invalid upload ticket or document." });
    }

    private static async Task<IResult> Download(Guid uploadId, ClaimsPrincipal principal,
        PrivateEvidenceStore store, CancellationToken cancellationToken)
    {
        if (!principal.HasClaim("amr", "mfa"))
            return Results.Problem("MFA step-up is required.", statusCode: 403);
        var record = await store.ReadAsync(uploadId, cancellationToken);
        return record is null ? Results.NotFound() :
            Results.File(Convert.FromBase64String(record.DataBase64), record.ContentType, "evidence");
    }
}
