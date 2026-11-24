using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.OpenApi;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Profiles;

public static class TeacherProfileEndpoints
{
    public static IEndpointRouteBuilder MapTeacherProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/teachers");

        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });

        group.MapPatch("/me/profile", (
            ClaimsPrincipal principal,
            HttpContext httpContext,
            TeacherProfileService service,
            CancellationToken ct) =>
            service.UpdateTeacherProfile(principal, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.TeacherOnly)
            .Accepts<UpdateTeacherProfileRequest>("application/json")
            .Produces<TeacherProfileResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .WithSummary("Update current teacher profile")
            .WithDescription("Allows an authenticated teacher to partially update their headline and bio.");

        // Security rationale for DisableAntiforgery:
        // This endpoint requires JWT Bearer authorization in the Authorization header.
        // Ambient browser credentials (cookies) are not accepted or used for authentication,
        // making the endpoint inherently immune to cross-site request forgery.
        group.MapPost("/me/identity-documents", (
            ClaimsPrincipal principal,
            HttpContext httpContext,
            TeacherIdentityDocumentService service,
            CancellationToken ct) =>
            service.UploadIdentityDocumentAsync(principal, httpContext, ct))
            .RequireAuthorization(AuthorizationPolicies.TeacherOnly)
            .DisableAntiforgery()
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<TeacherIdentityDocumentResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("Upload teacher verification evidence document")
            .WithDescription("Uploads an identity document (NIC_Front, NIC_Back, Degree_Cert, NIC) in PDF, JPEG, or PNG format up to 5 MB.")
            .WithOpenApi(operation =>
            {
                operation.RequestBody = new OpenApiRequestBody
                {
                    Description = "Multipart form data with documentType and file",
                    Required = true,
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        ["multipart/form-data"] = new OpenApiMediaType
                        {
                            Schema = new OpenApiSchema
                            {
                                Type = JsonSchemaType.Object,
                                Required = new HashSet<string> { "documentType", "file" },
                                Properties = new Dictionary<string, IOpenApiSchema>
                                {
                                    ["documentType"] = new OpenApiSchema
                                    {
                                        Type = JsonSchemaType.String,
                                        Description = "Evidence type: NIC_Front, NIC_Back, Degree_Cert, NIC"
                                    },
                                    ["file"] = new OpenApiSchema
                                    {
                                        Type = JsonSchemaType.String,
                                        Format = "binary",
                                        Description = "Document file (PDF, JPEG, PNG, max 5 MB)"
                                    }
                                }
                            }
                        }
                    }
                };
                return operation;
            });

        return app;
    }
}
