using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using URGuru.Modules.Catalog.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Infrastructure.Persistence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class StudentProfileApiTests
{
    [Fact]
    public async Task OwnProfileAndSubjectSelectionRequireStudentAndValidateCatalog()
    {
        var database = "student-profile-" + Guid.NewGuid();
        var userId = Guid.NewGuid();
        var streamId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<ProfilesDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<CatalogDbContext>>();
                services.RemoveAll<DbContextOptions<ProfilesDbContext>>();
                services.RemoveAll<DbContextOptions<CatalogDbContext>>();
                services.AddDbContext<ProfilesDbContext>(o => o.UseInMemoryDatabase(database));
                services.AddDbContext<CatalogDbContext>(o => o.UseInMemoryDatabase(database));
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("Test", _ => { });
            });
        });
        using (var scope = factory.Services.CreateScope())
        {
            var profiles = scope.ServiceProvider.GetRequiredService<ProfilesDbContext>();
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            profiles.StudentProfile.Add(new() { StudentId = Guid.NewGuid(), UserId = userId,
                StreamId = streamId, Grade = 12, ProfileStatus = "Active" });
            catalog.Stream.Add(new URGuru.Modules.Catalog.Domain.Entities.Stream
                { StreamId = streamId, IsActive = true });
            catalog.Subject.Add(new() { SubjectId = subjectId, IsActive = true });
            catalog.StreamSubject.Add(new() { StreamSubjectId = Guid.NewGuid(), StreamId = streamId,
                SubjectId = subjectId });
            catalog.SyllabusVersion.Add(new() { SyllabusId = Guid.NewGuid(), SubjectId = subjectId,
                IsCurrent = true });
            await profiles.SaveChangesAsync();
            await catalog.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/students/me")).StatusCode);
        client.DefaultRequestHeaders.Add("X-Test-User", userId.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Role", "Student");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/students/me")).StatusCode);

        var invalid = await client.PutAsJsonAsync("/api/v1/students/me/subjects",
            new { subjectIds = new[] { Guid.NewGuid() }, academicYear = 2026 });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var valid = await client.PutAsJsonAsync("/api/v1/students/me/subjects",
            new { subjectIds = new[] { subjectId }, academicYear = 2026 });
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
        using var result = JsonDocument.Parse(await client.GetStringAsync("/api/v1/students/me/subjects"));
        Assert.Single(result.RootElement.EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PutAsJsonAsync("/api/v1/students/me/learning-preferences",
                new { preferredMediumCode = "en", notificationEnabled = true,
                    studyReminderEnabled = true, subjectIds = new[] { subjectId }, academicYear = 2026 })).StatusCode);
        using var preferences = JsonDocument.Parse(
            await client.GetStringAsync("/api/v1/students/me/learning-preferences"));
        Assert.True(preferences.RootElement.GetProperty("studyReminderEnabled").GetBoolean());
    }
}

public sealed class TestAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-User", out var user) ||
            !Request.Headers.TryGetValue("X-Test-Role", out var role))
            return Task.FromResult(AuthenticateResult.NoResult());
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, user.ToString()),
            new(ClaimTypes.Role, role.ToString()) };
        if (Request.Headers.TryGetValue("X-Test-Amr", out var amr))
            claims.Add(new Claim("amr", amr.ToString()));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, "Test")));
    }
}
