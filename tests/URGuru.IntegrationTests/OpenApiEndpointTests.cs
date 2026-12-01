using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class OpenApiEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public OpenApiEndpointTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("AdminBootstrap:SkipStartupBootstrap", "true");
            builder.ConfigureLogging(logging => logging.ClearProviders());
        }).CreateClient();
    }

    [Fact]
    public async Task OpenApi_Document_Contains_Bearer_SecurityScheme()
    {
        var response = await _client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(json);
        Assert.NotNull(doc);

        var bearerScheme = doc["components"]?["securitySchemes"]?["Bearer"];
        Assert.NotNull(bearerScheme);
        Assert.Equal("http", bearerScheme["type"]?.GetValue<string>());
        Assert.Equal("bearer", bearerScheme["scheme"]?.GetValue<string>());
        Assert.Equal("JWT", bearerScheme["bearerFormat"]?.GetValue<string>());
    }

    [Fact]
    public async Task OpenApi_Document_Applies_Security_To_Protected_Endpoints_Only()
    {
        var response = await _client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(json);
        Assert.NotNull(doc);

        var paths = doc["paths"];
        Assert.NotNull(paths);

        // Protected endpoint: /api/v1/auth/me (GET)
        var meOperation = paths["/api/v1/auth/me"]?["get"];
        Assert.NotNull(meOperation);
        var meSecurity = meOperation["security"]?.AsArray();
        Assert.NotNull(meSecurity);
        Assert.NotEmpty(meSecurity);
        Assert.NotNull(meSecurity[0]?["Bearer"]);

        // Protected endpoint: /api/v1/auth/logout (POST)
        var logoutOperation = paths["/api/v1/auth/logout"]?["post"];
        Assert.NotNull(logoutOperation);
        var logoutSecurity = logoutOperation["security"]?.AsArray();
        Assert.NotNull(logoutSecurity);
        Assert.NotEmpty(logoutSecurity);
        Assert.NotNull(logoutSecurity[0]?["Bearer"]);

        // Public endpoint: /api/v1/auth/login (POST)
        var loginOperation = paths["/api/v1/auth/login"]?["post"];
        Assert.NotNull(loginOperation);
        var loginSecurity = loginOperation["security"];
        Assert.True(loginSecurity is null || (loginSecurity is JsonArray arr && arr.Count == 0));

        // Public endpoint: /api/v1/auth/register/student (POST)
        var registerOperation = paths["/api/v1/auth/register/student"]?["post"];
        Assert.NotNull(registerOperation);
        var registerSecurity = registerOperation["security"];
        Assert.True(registerSecurity is null || (registerSecurity is JsonArray regArr && regArr.Count == 0));
    }

    [Fact]
    public async Task Swagger_Ui_Is_Accessible_In_Development()
    {
        var response = await _client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task OpenApi_Document_Declares_Binary_Png_RequestBody_For_Teacher_Application_Image_Upload()
    {
        var response = await _client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        var doc = JsonNode.Parse(json);
        Assert.NotNull(doc);

        var putOp = doc["paths"]?["/api/v1/teachers/me/application/images/{slot}"]?["put"];
        Assert.NotNull(putOp);

        var requestBody = putOp["requestBody"];
        Assert.NotNull(requestBody);
        Assert.True(requestBody["required"]?.GetValue<bool>());

        var pngSchema = requestBody["content"]?["image/png"]?["schema"];
        Assert.NotNull(pngSchema);
        Assert.Equal("string", pngSchema["type"]?.GetValue<string>());
        Assert.Equal("binary", pngSchema["format"]?.GetValue<string>());

        var jpegSchema = requestBody["content"]?["image/jpeg"]?["schema"];
        Assert.NotNull(jpegSchema);
        Assert.Equal("string", jpegSchema["type"]?.GetValue<string>());
        Assert.Equal("binary", jpegSchema["format"]?.GetValue<string>());
    }
}
