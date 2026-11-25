using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace URGuru.Api.Discovery;

public static class DiscoveryEndpoints
{
    public static IEndpointRouteBuilder MapDiscoveryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/teachers").AllowAnonymous()
            .RequireRateLimiting("public-read").WithTags("Discovery");
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        group.MapGet("", (HttpContext http, DiscoveryService service, CancellationToken ct) =>
                service.Browse(http.Request.Query, ct))
            .Produces<Page<TeacherSummary>>().Produces(400).Produces(429)
            .WithSummary("Find public approved teachers")
            .WithDescription("Filters: search, subjectId, medium, minFee, maxFee, day, slot, hasDemo, page, pageSize, sort. See docs/Discovery/contract.md.");
        group.MapGet("/{teacherId}", (string teacherId, HttpContext http, DiscoveryService service, CancellationToken ct) =>
                service.Detail(teacherId, http.Request.Query, ct))
            .Produces<TeacherDetail>().Produces(400).Produces(404).Produces(429)
            .WithSummary("View a public approved teacher");
        group.MapGet("/{teacherId}/classes", (string teacherId, HttpContext http, DiscoveryService service, CancellationToken ct) =>
                service.Classes(teacherId, http.Request.Query, ct))
            .Produces<Page<PublicClass>>().Produces(400).Produces(404).Produces(429)
            .WithSummary("List a public teacher's published classes");
        return app;
    }
}
