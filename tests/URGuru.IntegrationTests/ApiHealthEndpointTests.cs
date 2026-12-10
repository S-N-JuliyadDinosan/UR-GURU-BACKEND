using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class ApiHealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public ApiHealthEndpointTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("AdminBootstrap:SkipStartupBootstrap", "true");
            builder.ConfigureLogging(logging => logging.ClearProviders());
        }).CreateClient();
    }

    [Fact]
    public async Task Health_Live_Returns_Ok()
    {
        var response = await _client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
