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
using URGuru.Modules.AuditReporting.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Infrastructure.Persistence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class AdminTeacherVerificationApiTests
{
    [Fact]
    public async Task ReviewerApprovesSubmittedTeacherAndHistoryIncludesProtectedReason()
    {
        var database = "teacher-review-" + Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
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
        using (var scope = factory.Services.CreateScope())
        {
            var profiles = scope.ServiceProvider.GetRequiredService<ProfilesDbContext>();
            profiles.TeacherProfile.Add(new() { TeacherId = teacherId, ApprovalStatus = "Pending" });
            profiles.TeacherVerification.Add(new() { VerificationId = Guid.NewGuid(),
                TeacherId = teacherId, Status = "Submitted", CreatedAt = DateTime.UtcNow,
                SubmittedAt = DateTime.UtcNow });
            await profiles.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        client.DefaultRequestHeaders.Add("X-Test-User", Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync("/api/v1/admin/teachers/verifications")).StatusCode);
        client.DefaultRequestHeaders.Add("X-Test-Amr", "mfa");
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync("/api/v1/admin/teachers/verifications")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync($"/api/v1/admin/teachers/{teacherId}/verification/approve",
                new { reason = "Qualifications independently verified" })).StatusCode);
        using var scope2 = factory.Services.CreateScope();
        var db = scope2.ServiceProvider.GetRequiredService<ProfilesDbContext>();
        Assert.Equal("Approved", (await db.TeacherProfile.SingleAsync()).ApprovalStatus);
        var history = await client.GetStringAsync($"/api/v1/admin/teachers/{teacherId}/verification/history");
        Assert.Contains("Qualifications independently verified", history);
    }
}
