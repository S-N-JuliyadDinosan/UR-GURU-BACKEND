using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace URGuru.UnitTests;

public sealed class ApiTrackerCoverageTests
{
    [Fact]
    public async Task SwaggerListsEveryConfiguredEmailAndProfileTrackerRoute()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment("Development"));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/swagger/index.html")).StatusCode);
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var ids = document.RootElement.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject())
            .Where(operation => operation.Value.TryGetProperty("operationId", out _))
            .Select(operation => operation.Value.GetProperty("operationId").GetString())
            .ToHashSet(StringComparer.Ordinal);
        var expected = Enumerable.Range(1, 30).Where(number => number is not (11 or 12))
            .Select(number => $"IDE-{number:D3}")
            .Concat(Enumerable.Range(1, 35).Select(number => $"PRO-{number:D3}"));
        foreach (var id in expected) Assert.Contains(id, ids);
        Assert.DoesNotContain("IDE-011", ids);
        Assert.DoesNotContain("IDE-012", ids);
    }
}
