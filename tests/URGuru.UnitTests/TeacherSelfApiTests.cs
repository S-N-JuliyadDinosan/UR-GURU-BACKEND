using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using URGuru.Modules.Profiles.Infrastructure.Persistence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class TeacherSelfApiTests
{
    [Fact]
    public async Task TeacherCanEditOwnProfileAndWithdrawOnlyOwnPendingSubject()
    {
        var database = "teacher-self-" + Guid.NewGuid();
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var ownSubjectId = Guid.NewGuid();
        var otherSubjectId = Guid.NewGuid();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<ProfilesDbContext>>();
                services.RemoveAll<DbContextOptions<ProfilesDbContext>>();
                services.AddDbContext<ProfilesDbContext>(o => o.UseInMemoryDatabase(database));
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
            profiles.TeacherProfile.AddRange(
                new() { TeacherId = teacherId, UserId = userId, PublicName = "Original" },
                new() { TeacherId = Guid.NewGuid(), UserId = Guid.NewGuid(), PublicName = "Other" });
            profiles.TeacherSubject.AddRange(
                new() { TeacherSubjectId = ownSubjectId, TeacherId = teacherId, ApprovalStatus = "Pending" },
                new() { TeacherSubjectId = otherSubjectId, TeacherId = Guid.NewGuid(), ApprovalStatus = "Pending" });
            await profiles.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/teachers/me")).StatusCode);
        client.DefaultRequestHeaders.Add("X-Test-User", userId.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Role", "Teacher");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/teachers/me")).StatusCode);
        var edit = await client.PatchAsJsonAsync("/api/v1/teachers/me", new { publicName = "Updated" });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.DeleteAsync($"/api/v1/teachers/me/subjects/{otherSubjectId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.DeleteAsync($"/api/v1/teachers/me/subjects/{ownSubjectId}")).StatusCode);
    }
}
