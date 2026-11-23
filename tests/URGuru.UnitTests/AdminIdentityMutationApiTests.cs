using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using URGuru.Api.Infrastructure.Auth;
using URGuru.Modules.AuditReporting.Infrastructure.Persistence;
using URGuru.Modules.Identity.Infrastructure.Persistence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class AdminIdentityMutationApiTests
{
    [Fact]
    public async Task StatusChangeRequiresStepUpRevokesSessionsAndProtectsReason()
    {
        var database = "admin-mutation-" + Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AuditReportingDbContext>>();
                services.RemoveAll<DbContextOptions<IdentityDbContext>>();
                services.RemoveAll<DbContextOptions<AuditReportingDbContext>>();
                services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database));
                services.AddDbContext<AuditReportingDbContext>(o => o.UseInMemoryDatabase(database));
                services.RemoveAll<IDataProtectionProvider>();
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("Test", _ => { });
            });
        });
        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            identity.UserAccount.AddRange(
                new() { UserId = actorId, AccountStatus = "Active", EmailVerifiedAt = DateTime.UtcNow },
                new() { UserId = targetId, AccountStatus = "Active", EmailVerifiedAt = DateTime.UtcNow });
            identity.AuthSession.Add(new() { SessionId = Guid.NewGuid(), UserId = targetId,
                RefreshTokenHash = "test", CreatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddDays(1) });
            await identity.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        client.DefaultRequestHeaders.Add("X-Test-User", actorId.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
        var noMfa = await client.PatchAsJsonAsync($"/api/v1/admin/users/{targetId}/status",
            new { status = "Suspended", reason = "Documented security concern" });
        Assert.Equal(HttpStatusCode.Forbidden, noMfa.StatusCode);
        client.DefaultRequestHeaders.Add("X-Test-Amr", "mfa");
        var changed = await client.PatchAsJsonAsync($"/api/v1/admin/users/{targetId}/status",
            new { status = "Suspended", reason = "Documented security concern" });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        using var scope2 = factory.Services.CreateScope();
        var identity2 = scope2.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var audit = scope2.ServiceProvider.GetRequiredService<AuditReportingDbContext>();
        Assert.Equal("Suspended", (await identity2.UserAccount.SingleAsync(u => u.UserId == targetId)).AccountStatus);
        Assert.All(await identity2.AuthSession.Where(s => s.UserId == targetId).ToArrayAsync(),
            s => Assert.NotNull(s.RevokedAt));
        var reason = await audit.AuditReason.SingleAsync();
        Assert.DoesNotContain("Documented security concern", reason.ProtectedText);
        Assert.Equal("Documented security concern",
            scope2.ServiceProvider.GetRequiredService<AdminAuditCoordinator>().UnprotectReason(reason.ProtectedText));
    }
}
