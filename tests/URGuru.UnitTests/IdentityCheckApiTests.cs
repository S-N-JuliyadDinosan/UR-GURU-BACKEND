using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using URGuru.Modules.AuditReporting.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Infrastructure.Persistence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class IdentityCheckApiTests
{
    [Fact]
    public async Task OwnerUploadsEvidenceAndAdminApprovesWithAudit()
    {
        var database = "identity-check-" + Guid.NewGuid();
        var root = Path.Combine(Path.GetTempPath(), "urguru-check-docs-" + Guid.NewGuid().ToString("N"));
        var userId = Guid.NewGuid();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["PrivateEvidence:Root"] = root }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<ProfilesDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AuditReportingDbContext>>();
                services.RemoveAll<DbContextOptions<ProfilesDbContext>>();
                services.RemoveAll<DbContextOptions<AuditReportingDbContext>>();
                services.AddDbContext<ProfilesDbContext>(o => o.UseInMemoryDatabase(database));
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
        Guid uploadId = Guid.Empty;
        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
            client.DefaultRequestHeaders.Add("X-Test-User", userId.ToString());
            client.DefaultRequestHeaders.Add("X-Test-Role", "Student");
            var started = await client.PostAsJsonAsync("/api/v1/identity-checks",
                new { checkType = "Document", verificationMethod = "ManualReview" });
            Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
            using var startedJson = JsonDocument.Parse(await started.Content.ReadAsStringAsync());
            var checkId = startedJson.RootElement.GetProperty("identityCheckId").GetGuid();
            var init = await client.PostAsync($"/api/v1/identity-checks/{checkId}/documents/upload-init", null);
            Assert.Equal(HttpStatusCode.OK, init.StatusCode);
            using var initJson = JsonDocument.Parse(await init.Content.ReadAsStringAsync());
            uploadId = initJson.RootElement.GetProperty("uploadId").GetGuid();
            using var upload = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/private-uploads/{uploadId}");
            upload.Headers.Add("X-Upload-Ticket", initJson.RootElement.GetProperty("uploadTicket").GetString());
            upload.Headers.Add("X-Upload-Purpose", "IdentityCheck");
            upload.Content = new ByteArrayContent(Encoding.UTF8.GetBytes("private ID document"));
            upload.Content.Headers.ContentType = new("application/pdf");
            Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(upload)).StatusCode);
            Assert.Equal(HttpStatusCode.Accepted,
                (await client.PostAsJsonAsync($"/api/v1/identity-checks/{checkId}/documents/complete",
                    new { uploadId, evidenceType = "NationalId" })).StatusCode);
            client.DefaultRequestHeaders.Remove("X-Test-Role");
            client.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
            client.DefaultRequestHeaders.Add("X-Test-Amr", "mfa");
            Assert.Equal(HttpStatusCode.OK,
                (await client.GetAsync("/api/v1/admin/identity-checks")).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent,
                (await client.PostAsJsonAsync($"/api/v1/admin/identity-checks/{checkId}/decide",
                    new { decision = "Approved", reason = "Document matched identity details" })).StatusCode);
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ProfilesDbContext>();
            Assert.Equal("Approved", (await db.IdentityCheck.SingleAsync()).Status);
            Assert.NotNull((await db.IdentityCheck.SingleAsync()).VerifiedAt);
        }
        finally
        {
            var file = Path.Combine(root, uploadId.ToString("N") + ".evidence");
            if (File.Exists(file)) File.Delete(file);
            if (Directory.Exists(root)) Directory.Delete(root);
        }
    }
}
