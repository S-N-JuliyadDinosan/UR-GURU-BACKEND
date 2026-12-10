using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("URGURU_TEST_SQLSERVER")))
            Skip = "Set URGURU_TEST_SQLSERVER to a SQL Server connection with permission to create a disposable test database.";
    }
}

public sealed class SqlServerAuthTests
{
    [SqlServerFact]
    public async Task Migrations_rotation_concurrency_and_password_reset_work_on_sql_server()
    {
        // Never use or delete the configured development database. Only this generated
        // database belongs to this test, even if the supplied connection names another DB.
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("URGURU_TEST_SQLSERVER"))
        {
            InitialCatalog = "URGuru_AuthTests_" + Guid.NewGuid().ToString("N")
        };
        using var host = new AuthFlowTests.AuthHost(connection.ConnectionString);
        try
        {
            using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using (var scope = host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.False(db.Database.HasPendingModelChanges());
            }
            await AuthFlowTests.RegisterAndVerify(client, host, "sql@example.test");
            var first = await AuthFlowTests.Login(client, "sql@example.test", "Valid!Pass123");
            var rotated = await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(first.RefreshToken));
            Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
            var second = (await rotated.Content.ReadFromJsonAsync<TokenResponse>())!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.AccessToken);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.AccessToken);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);

            // A replay revokes the winning replacement, with no deadlock or 500.
            var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
                client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(second.RefreshToken))));
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Unauthorized);
            var winner = (await responses.Single(r => r.IsSuccessStatusCode).Content.ReadFromJsonAsync<TokenResponse>())!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", winner.AccessToken);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
            foreach (var response in responses) response.Dispose();

            var active = await AuthFlowTests.Login(client, "sql@example.test", "Valid!Pass123");
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new EmailRequest("sql@example.test"))).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/reset-password",
                new ResetRequest("sql@example.test", host.Email.ResetToken!, "Changed!Pass123"))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(active.RefreshToken))).StatusCode);
            await AuthFlowTests.Login(client, "sql@example.test", "Changed!Pass123");
        }
        finally
        {
            using var scope = host.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<URGuruDbContext>().Database.EnsureDeletedAsync();
        }
    }
}
