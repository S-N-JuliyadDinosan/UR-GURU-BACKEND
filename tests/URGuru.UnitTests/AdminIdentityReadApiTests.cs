using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using URGuru.Modules.Identity.Infrastructure.Persistence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class AdminIdentityReadApiTests
{
    [Fact]
    public async Task AdminAccountViewsExcludeCredentialSecrets()
    {
        var database = "admin-identity-" + Guid.NewGuid();
        var userId = Guid.NewGuid();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
                services.RemoveAll<DbContextOptions<IdentityDbContext>>();
                services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database));
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("Test", _ => { });
            });
        });
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.UserAccount.Add(new() { UserId = userId, Email = "person@example.test",
                PasswordHash = "NEVER-EXPOSE-THIS", AccountStatus = "Active" });
            db.AuthSession.Add(new() { SessionId = Guid.NewGuid(), UserId = userId,
                RefreshTokenHash = "ALSO-SECRET", CreatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddDays(1) });
            await db.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/admin/users")).StatusCode);
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add("X-Test-Role", "Student");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/users")).StatusCode);
        client.DefaultRequestHeaders.Remove("X-Test-Role");
        client.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
        var response = await client.GetAsync($"/api/v1/admin/users/{userId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("NEVER-EXPOSE-THIS", body);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/v1/admin/users/{userId}/sessions")).StatusCode);
        Assert.DoesNotContain("ALSO-SECRET",
            await client.GetStringAsync($"/api/v1/admin/users/{userId}/sessions"));
    }
}
