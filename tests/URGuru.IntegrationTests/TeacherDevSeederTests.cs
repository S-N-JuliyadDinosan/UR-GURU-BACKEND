using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using URGuru.Api.Persistence;
using URGuru.Api.Profiles;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class TeacherDevSeederTests
{
    [Fact]
    public async Task Seeder_creates_approved_teacher_with_Teacher123_password_and_is_idempotent()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        TeacherSeedResult first;
        using (var scope = host.Services.CreateScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<TeacherDevSeeder>();
            first = await seeder.SeedApprovedTeacherAsync();
        }

        Assert.Equal(0, first.ExitCode);
        Assert.NotNull(first.TeacherUserId);
        Assert.NotNull(first.TeacherProfileId);
        Assert.NotNull(first.ClassId);
        Assert.NotNull(first.BatchId);

        // Idempotent re-run reuses the same teacher, profile, class, and batch
        TeacherSeedResult second;
        using (var scope = host.Services.CreateScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<TeacherDevSeeder>();
            second = await seeder.SeedApprovedTeacherAsync(resetPasswordIfExists: true);
        }

        Assert.Equal(0, second.ExitCode);
        Assert.Equal(first.TeacherUserId, second.TeacherUserId);
        Assert.Equal(first.TeacherProfileId, second.TeacherProfileId);
        Assert.Equal(first.ClassId, second.ClassId);
        Assert.Equal(first.BatchId, second.BatchId);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync(p => p.Id == first.TeacherProfileId);
            Assert.Equal(VerificationStatus.Approved, profile.VerificationStatus);
            Assert.True(profile.IsPublished);
        }

        // Seeded teacher can log in with Teacher@123 and access ApprovedTeacher endpoints
        var token = await AuthFlowTests.Login(client, TeacherDevSeeder.DefaultEmail, "Teacher@123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var classesRes = await client.GetAsync("/api/v1/teacher/classes");
        Assert.Equal(HttpStatusCode.OK, classesRes.StatusCode);
    }

    [Fact]
    public async Task Seeder_refuses_to_run_outside_development_environment()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        using var scope = host.Services.CreateScope();
        var env = new FakeNonDevHostEnvironment();
        var seeder = new TeacherDevSeeder(
            scope.ServiceProvider.GetRequiredService<URGuruDbContext>(),
            scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<URGuru.Modules.Identity.Domain.ApplicationUser>>(),
            scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.RoleManager<URGuru.Modules.Identity.Domain.ApplicationRole>>(),
            env,
            scope.ServiceProvider.GetRequiredService<URGuru.BuildingBlocks.Core.IClock>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<TeacherDevSeeder>.Instance);

        var result = await seeder.SeedApprovedTeacherAsync();
        Assert.Equal(1, result.ExitCode);
    }

    private sealed class FakeNonDevHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "URGuru.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
