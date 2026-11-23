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
using URGuru.Modules.Catalog.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Infrastructure.Persistence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class TeacherVerificationApiTests
{
    [Fact]
    public async Task TeacherUploadsPrivateEvidenceAndSubmitsVerification()
    {
        var database = "teacher-verification-" + Guid.NewGuid();
        var root = Path.Combine(Path.GetTempPath(), "urguru-teacher-docs-" + Guid.NewGuid().ToString("N"));
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["PrivateEvidence:Root"] = root }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<ProfilesDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<CatalogDbContext>>();
                services.RemoveAll<DbContextOptions<ProfilesDbContext>>();
                services.RemoveAll<DbContextOptions<CatalogDbContext>>();
                services.AddDbContext<ProfilesDbContext>(o => o.UseInMemoryDatabase(database));
                services.AddDbContext<CatalogDbContext>(o => o.UseInMemoryDatabase(database));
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
            using (var scope = factory.Services.CreateScope())
            {
                var profiles = scope.ServiceProvider.GetRequiredService<ProfilesDbContext>();
                var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                profiles.TeacherProfile.Add(new() { TeacherId = teacherId, UserId = userId,
                    ApprovalStatus = "Pending" });
                catalog.Subject.Add(new() { SubjectId = subjectId, IsActive = true });
                await profiles.SaveChangesAsync();
                await catalog.SaveChangesAsync();
            }
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
            client.DefaultRequestHeaders.Add("X-Test-User", userId.ToString());
            client.DefaultRequestHeaders.Add("X-Test-Role", "Teacher");
            var init = await client.PostAsync("/api/v1/teachers/me/verification/documents/upload-init", null);
            Assert.Equal(HttpStatusCode.OK, init.StatusCode);
            using var initJson = JsonDocument.Parse(await init.Content.ReadAsStringAsync());
            uploadId = initJson.RootElement.GetProperty("uploadId").GetGuid();
            var ticket = initJson.RootElement.GetProperty("uploadTicket").GetString();
            using var upload = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/private-uploads/{uploadId}");
            upload.Headers.Add("X-Upload-Ticket", ticket);
            upload.Headers.Add("X-Upload-Purpose", "TeacherVerification");
            upload.Content = new ByteArrayContent(Encoding.UTF8.GetBytes("private document"));
            upload.Content.Headers.ContentType = new("application/pdf");
            Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(upload)).StatusCode);
            Assert.Equal(HttpStatusCode.OK,
                (await client.PostAsJsonAsync("/api/v1/teachers/me/verification/documents/complete",
                    new { uploadId, evidenceType = "Qualification" })).StatusCode);
            Assert.Equal(HttpStatusCode.Accepted,
                (await client.PostAsync("/api/v1/teachers/me/verification", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Accepted,
                (await client.PostAsJsonAsync("/api/v1/teachers/me/subjects",
                    new { subjectId, mediumCode = "en", evidenceUploadId = uploadId })).StatusCode);
            using var scope2 = factory.Services.CreateScope();
            var db = scope2.ServiceProvider.GetRequiredService<ProfilesDbContext>();
            Assert.Equal("Submitted", (await db.TeacherVerification.SingleAsync()).Status);
            Assert.Single(await db.VerificationEvidence.ToArrayAsync());
        }
        finally
        {
            var file = Path.Combine(root, uploadId.ToString("N") + ".evidence");
            if (File.Exists(file)) File.Delete(file);
            if (Directory.Exists(root)) Directory.Delete(root);
        }
    }
}
