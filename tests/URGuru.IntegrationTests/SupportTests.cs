using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Support;
using URGuru.Api.Persistence;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Safeguarding.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class SupportTests
{
    [Fact]
    public async Task Cases_are_private_and_admin_decisions_are_audited()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/support/me/cases")).StatusCode);
        await AuthFlowTests.RegisterAndVerify(client, host, "support-owner@example.test");
        var owner = await AuthFlowTests.Login(client, "support-owner@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
        var created = await client.PostAsJsonAsync("/api/v1/support/cases", new CreateSupportCaseRequest("Safeguarding", " Concern ", " Confidential report "));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Contains("no-store", created.Headers.CacheControl!.ToString());
        var item = (await created.Content.ReadFromJsonAsync<SupportCaseResponse>())!;
        Assert.Equal("High", item.Priority);
        Assert.Equal("Concern", item.Subject);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/support/cases")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/api/v1/admin/support/cases/{item.Id}", new UpdateSupportCaseRequest("Resolved", null, null, "Unauthorized review"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/support/cases", new CreateSupportCaseRequest("99", "x", "y"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/support/me/cases?pageSize=101")).StatusCode);
        foreach (var invalid in new[] {
            new CreateSupportCaseRequest("HelpRequest", " ", "details"),
            new CreateSupportCaseRequest("Complaint", "subject", new string('x', 4001)),
            new CreateSupportCaseRequest(null, "subject", "details") })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/support/cases", invalid)).StatusCode);

        await AuthFlowTests.RegisterAndVerify(client, host, "support-admin@example.test");
        var other = await AuthFlowTests.Login(client, "support-admin@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", other.AccessToken);
        var privateList = await client.GetFromJsonAsync<SupportPage<SupportCaseResponse>>("/api/v1/support/me/cases");
        Assert.Empty(privateList!.Items);
        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.AddToRoleAsync((await users.FindByEmailAsync("support-admin@example.test"))!, UserRoles.Admin)).Succeeded);
        }
        var admin = await AuthFlowTests.Login(client, "support-admin@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
        var queue = await client.GetFromJsonAsync<SupportPage<AdminSupportCaseResponse>>("/api/v1/admin/support/cases?caseType=Safeguarding");
        Assert.Single(queue!.Items);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            foreach (var priority in new[] { SupportCasePriority.Low, SupportCasePriority.Medium, SupportCasePriority.Critical })
                db.SupportCases.Add(new SupportCase { Id = Guid.NewGuid(), ReporterUserId = queue.Items[0].ReporterUserId,
                    CaseType = SupportCaseType.HelpRequest, Priority = priority, Subject = "Order test", Description = "Details" });
            await db.SaveChangesAsync();
        }
        var sorted = await client.GetFromJsonAsync<SupportPage<AdminSupportCaseResponse>>("/api/v1/admin/support/cases");
        Assert.Equal(new[] { "Critical", "High", "Medium", "Low" }, sorted!.Items.Select(c => c.Case.Priority));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/support/me/cases?page=2147483647&pageSize=100")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/admin/support/cases?status=invalid")).StatusCode);
        var route = $"/api/v1/admin/support/cases/{item.Id}";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync(route, new UpdateSupportCaseRequest(null, null, Guid.NewGuid(), "assign"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PatchAsJsonAsync($"/api/v1/admin/support/cases/{Guid.NewGuid()}", new UpdateSupportCaseRequest("UnderReview", null, null, "review"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync(route, new UpdateSupportCaseRequest("Resolved", null, null, " "))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync(route, new UpdateSupportCaseRequest("Closed", null, null, "close"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync(route, new UpdateSupportCaseRequest("Escalated", null, null, "Escalation review"))).StatusCode);
        var resolved = await client.PatchAsJsonAsync(route, new UpdateSupportCaseRequest("Resolved", "Critical", null, "Internal review completed"));
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        var result = (await resolved.Content.ReadFromJsonAsync<AdminSupportCaseResponse>())!;
        Assert.NotNull(result.Case.ResolvedAtUtc);
        Assert.Equal(2, result.Actions.Count);
        Assert.Contains(result.Actions, a => a.Notes == "Internal review completed");
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsJsonAsync(route, new UpdateSupportCaseRequest("Closed", null, null, "Completed"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync(route, new UpdateSupportCaseRequest("Open", null, null, "Reopen"))).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
        var ownJson = await client.GetStringAsync("/api/v1/support/me/cases");
        Assert.DoesNotContain("Internal review completed", ownJson);
        Assert.DoesNotContain("actorUserId", ownJson);
    }
}
