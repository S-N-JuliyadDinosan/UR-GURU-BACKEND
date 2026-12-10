using System.Security.Claims;
using URGuru.BuildingBlocks.Security;

namespace URGuru.Api.Curriculum;

public static class CurriculumEndpoints
{
    public static IEndpointRouteBuilder MapCurriculumEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/curriculum").RequireAuthorization().WithTags("Curriculum");
        group.MapGet("/streams", (CurriculumService service, CancellationToken ct) => service.Streams(ct))
            .Produces<StreamResponse[]>().Produces(401).WithSummary("List active launch streams");
        group.MapGet("/subjects", (Guid streamId, int grade, string medium, CurriculumService service, CancellationToken ct) =>
            service.Subjects(streamId, grade, medium, ct)).Produces<SubjectResponse[]>().Produces(400).Produces(401).Produces(404)
            .WithSummary("List active stream subjects with a current syllabus");
        group.MapGet("/syllabuses", (Guid subjectId, CurriculumService service, CancellationToken ct) => service.Syllabuses(subjectId, ct))
            .Produces<SyllabusResponse[]>().Produces(400).Produces(401).Produces(404).WithSummary("List subject syllabus versions");
        group.MapGet("/topics", (Guid subjectId, Guid syllabusVersionId, CurriculumService service, CancellationToken ct) =>
            service.Topics(subjectId, syllabusVersionId, ct)).Produces<TopicResponse[]>().Produces(400).Produces(401).Produces(404)
            .WithSummary("List ordered topics for a subject and syllabus version");

        app.MapPut("/api/v1/students/me/academic-profile", (ClaimsPrincipal principal, AcademicProfileRequest request,
            CurriculumService service, CancellationToken ct) => service.UpdateAcademicProfile(principal, request, ct))
            .RequireAuthorization(AuthorizationPolicies.StudentOnly).WithTags("Curriculum")
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                context.HttpContext.Response.Headers.Pragma = "no-cache";
                return await next(context);
            }).Produces<AcademicProfileResponse>().Produces(400).Produces(401).Produces(403).Produces(404).Produces(409)
            .WithSummary("Replace current student's academic selections")
            .WithDescription("Full replacement: grade, medium, streamId and distinct subjectIds are required. Does not enroll in paid classes. Active enrollments prevent changed selections; identical retries are allowed.");
        return app;
    }
}
