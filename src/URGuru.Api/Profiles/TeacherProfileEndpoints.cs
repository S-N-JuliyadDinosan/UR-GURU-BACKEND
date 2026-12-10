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
        var hr = app.MapGroup("/api/v1/hr/teacher-applications")
            .WithTags("Teacher Interviews").RequireAuthorization(AuthorizationPolicies.AdminOrHr);
        hr.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });
        hr.MapGet("", (int? page, int? pageSize, TeacherInterviewService service, CancellationToken ct) =>
            service.Queue(page, pageSize, ct)).Produces<InterviewQueueItem[]>(200).Produces(401).Produces(403);
        hr.MapGet("/{teacherId:guid}/interviews", (Guid teacherId, TeacherInterviewService service, CancellationToken ct) =>
            service.StaffHistory(teacherId, ct)).Produces<StaffInterview[]>(200).Produces(401).Produces(403).Produces(404);
        hr.MapPost("/{teacherId:guid}/interviews", (Guid teacherId, ClaimsPrincipal principal,
            ScheduleInterviewRequest request, TeacherInterviewService service, CancellationToken ct) =>
            service.Schedule(teacherId, principal, request, ct))
            .Accepts<ScheduleInterviewRequest>("application/json").Produces<StaffInterview>(201)
            .Produces(401).Produces(403).Produces(404).Produces(409).ProducesProblem(503);
        hr.MapPost("/{teacherId:guid}/interviews/{interviewId:guid}/outcome",
            (Guid teacherId, Guid interviewId, ClaimsPrincipal principal, InterviewOutcomeRequest request,
                TeacherInterviewService service, CancellationToken ct) =>
                service.Outcome(teacherId, interviewId, principal, request, ct))
            .Accepts<InterviewOutcomeRequest>("application/json").Produces<StaffInterview>(200)
            .Produces(401).Produces(403).Produces(404).Produces(409);
        hr.MapPost("/{teacherId:guid}/interviews/{interviewId:guid}/retry-notification",
            (Guid teacherId, Guid interviewId, ClaimsPrincipal principal,
                TeacherInterviewService service, CancellationToken ct) =>
                service.RetryNotification(teacherId, interviewId, principal, ct))
            .Produces<StaffInterview>(200).Produces(401).Produces(403).Produces(404)
            .Produces(409).ProducesProblem(503);
        var precheck = app.MapGroup("/api/v1/admin/teacher-applications")
            .WithTags("Teacher Precheck").RequireAuthorization(AuthorizationPolicies.AdminOnly);
        precheck.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers.Pragma = "no-cache";
            return await next(context);
        });
        precheck.MapGet("", (int? page, int? pageSize, TeacherPrecheckService service, CancellationToken ct) =>
            service.Queue(page, pageSize, ct)).Produces<PrecheckQueueItem[]>(200).Produces(401).Produces(403);
        precheck.MapGet("/{teacherId:guid}", (Guid teacherId, TeacherPrecheckService service, CancellationToken ct) =>
            service.Detail(teacherId, ct)).Produces<PrecheckDetail>(200).Produces(401).Produces(403).Produces(404);
        precheck.MapGet("/{teacherId:guid}/images/{documentId:guid}",
            (Guid teacherId, Guid documentId, TeacherPrecheckService service, CancellationToken ct) =>
                service.Image(teacherId, documentId, ct))
            .Produces(200, contentType: "image/png", additionalContentTypes: ["image/jpeg"])
            .Produces(401).Produces(403).Produces(404).ProducesProblem(503);
        precheck.MapPost("/{teacherId:guid}/precheck",
            (Guid teacherId, ClaimsPrincipal principal, PrecheckDecisionRequest request,
                TeacherPrecheckService service, CancellationToken ct) =>
                service.Decide(teacherId, principal, request, ct))
            .Accepts<PrecheckDecisionRequest>("application/json")
            .Produces(200).Produces(401).Produces(403).Produces(404).Produces(409);
        precheck.MapGet("/{teacherId:guid}/interviews", (Guid teacherId, TeacherInterviewService service,
            CancellationToken ct) => service.StaffHistory(teacherId, ct))
            .Produces<StaffInterview[]>(200).Produces(401).Produces(403).Produces(404);
        precheck.MapGet("/final-review", (int? page, int? pageSize,
            TeacherFinalReviewService service, CancellationToken ct) => service.Queue(page, pageSize, ct))
            .Produces<FinalReviewItem[]>(200).Produces(401).Produces(403);
        precheck.MapGet("/{teacherId:guid}/final-reviews", (Guid teacherId,
            TeacherFinalReviewService service, CancellationToken ct) => service.History(teacherId, ct))
            .Produces<FinalReviewHistory[]>(200).Produces(401).Produces(403).Produces(404);
        precheck.MapPost("/{teacherId:guid}/final-review", (Guid teacherId, ClaimsPrincipal principal,
            FinalDecisionRequest request, TeacherFinalReviewService service, CancellationToken ct) =>
                service.Decide(teacherId, principal, request, ct))
            .Accepts<FinalDecisionRequest>("application/json").Produces<FinalReviewHistory>(200)
            .Produces(401).Produces(403).Produces(404).Produces(409).ProducesProblem(503);
        precheck.MapPost("/{teacherId:guid}/final-reviews/{reviewId:guid}/retry-notification",
            (Guid teacherId, Guid reviewId, ClaimsPrincipal principal,
                TeacherFinalReviewService service, CancellationToken ct) =>
                service.RetryNotification(teacherId, reviewId, principal, ct))
            .Produces<FinalReviewHistory>(200).Produces(401).Produces(403).Produces(404)
            .Produces(409).ProducesProblem(503);
        var application = app.MapGroup("/api/v1/teachers/me/application")
            .WithTags("Teacher Application").RequireAuthorization(AuthorizationPolicies.TeacherOnly);
        application.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        application.MapGet("", (ClaimsPrincipal principal, TeacherApplicationService service, CancellationToken ct) =>
            service.Get(principal, ct)).Produces<TeacherApplicationResponse>(200).Produces(401).Produces(404);
        application.MapGet("/subjects", (ClaimsPrincipal principal, string streamCode,
            TeacherApplicationService service, CancellationToken ct) => service.Subjects(principal, streamCode, ct))
            .Produces<TeacherApplicationSubjectResponse[]>(200).Produces(400).Produces(401).Produces(404);
        application.MapGet("/status", (ClaimsPrincipal principal, TeacherApplicationService service, CancellationToken ct) =>
            service.Get(principal, ct)).Produces<TeacherApplicationResponse>(200).Produces(401).Produces(404);
        application.MapGet("/interviews", (ClaimsPrincipal principal, TeacherInterviewService service, CancellationToken ct) =>
            service.TeacherHistory(principal, ct)).Produces<TeacherInterviewView[]>(200).Produces(401).Produces(404);
        application.MapGet("/final-reviews", (ClaimsPrincipal principal, TeacherFinalReviewService service,
            CancellationToken ct) => service.TeacherHistory(principal, ct)).Produces(200).Produces(401).Produces(404);
        application.MapPut("", (ClaimsPrincipal principal, SaveTeacherApplicationRequest request,
            TeacherApplicationService service, CancellationToken ct) => service.Save(principal, request, ct))
            .Accepts<SaveTeacherApplicationRequest>("application/json")
            .Produces<TeacherApplicationResponse>(200).Produces(401).Produces(404).Produces(409);
        application.MapDelete("/images/{slot}", (string slot, ClaimsPrincipal principal,
            TeacherApplicationService service, CancellationToken ct) => service.RemoveImage(slot, principal, ct))
            .Produces(204).Produces(400).Produces(401).Produces(403).Produces(404).Produces(409)
            .ProducesProblem(503)
            .WithSummary("Remove a teacher application image");
        application.MapPut("/images/{slot}", (string slot, HttpContext http, ClaimsPrincipal principal,
            TeacherApplicationService service, CancellationToken ct) => service.Upload(slot, http, principal, ct))
            .Produces<TeacherApplicationResponse>(200).Produces(400).Produces(401).Produces(404).Produces(409)
            .ProducesProblem(413).ProducesProblem(415).ProducesProblem(503)
            .WithSummary("Upload teacher application image")
            .WithDescription("Uploads a raw PNG or JPEG image (Content-Type: image/png or image/jpeg, max 5 MB) for slot NIC_Front, NIC_Back, or Face.")
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                if (operation.Parameters is { Count: > 0 })
                {
                    foreach (var parameter in operation.Parameters)
                    {
                        if (string.Equals(parameter.Name, "slot", StringComparison.OrdinalIgnoreCase) &&
                            parameter is OpenApiParameter openApiParam)
                        {
                            openApiParam.Description = "Image slot: NIC_Front, NIC_Back, or Face";
                        }
                    }
                }
                operation.RequestBody = new OpenApiRequestBody
                {
                    Description = "Raw PNG or JPEG image binary (Content-Type: image/png or image/jpeg, max 5 MB)",
                    Required = true,
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        ["image/png"] = new OpenApiMediaType
                        {
                            Schema = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String,
                                Format = "binary"
                            }
                        },
                        ["image/jpeg"] = new OpenApiMediaType
                        {
                            Schema = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String,
                                Format = "binary"
                            }
                        }
                    }
                };
                return Task.CompletedTask;
            });
        application.MapPost("/submit", (ClaimsPrincipal principal, TeacherApplicationService service, CancellationToken ct) =>
            service.Submit(principal, ct)).Produces<TeacherApplicationResponse>(200)
            .Produces(401).Produces(404).ProducesProblem(409);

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
