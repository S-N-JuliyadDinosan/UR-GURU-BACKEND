using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using URGuru.Api.Persistence;
using URGuru.Api.Profiles;
using URGuru.Modules.Identity.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class StudentDevSeederTests
{
    [Fact]
    public async Task SeedStudentAsync_seeds_student_enrollment_is_idempotent_and_can_access_student_endpoints()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        StudentSeedResult firstResult;
        using (var scope = host.Services.CreateScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<StudentDevSeeder>();
            firstResult = await seeder.SeedStudentAsync();
        }

        Assert.Equal(0, firstResult.ExitCode);
        Assert.NotNull(firstResult.StudentUserId);
        Assert.NotNull(firstResult.StudentProfileId);
        Assert.NotNull(firstResult.BatchId);
        Assert.NotNull(firstResult.EnrollmentId);

        StudentSeedResult secondResult;
        using (var scope = host.Services.CreateScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<StudentDevSeeder>();
            secondResult = await seeder.SeedStudentAsync(resetPasswordIfExists: true);

            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            Assert.Equal(1, await db.StudentProfiles.CountAsync(p => p.UserId == firstResult.StudentUserId));
            Assert.Equal(1, await db.Enrollments.CountAsync(e => e.StudentId == firstResult.StudentProfileId));
        }

        Assert.Equal(0, secondResult.ExitCode);
        Assert.Equal(firstResult.StudentUserId, secondResult.StudentUserId);
        Assert.Equal(firstResult.StudentProfileId, secondResult.StudentProfileId);
        Assert.Equal(firstResult.BatchId, secondResult.BatchId);
        Assert.Equal(firstResult.EnrollmentId, secondResult.EnrollmentId);

        var token = await AuthFlowTests.Login(
            client,
            StudentDevSeeder.DefaultEmail,
            StudentDevSeeder.DefaultPassword);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var enrollmentsResponse = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, enrollmentsResponse.StatusCode);

        var body = await enrollmentsResponse.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.Contains(firstResult.BatchId.Value.ToString(), body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(firstResult.EnrollmentId.Value.ToString(), body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SeedStudentAsync_refuses_to_run_outside_development()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using var scope = host.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var seeder = new StudentDevSeeder(
            sp.GetRequiredService<URGuruDbContext>(),
            sp.GetRequiredService<UserManager<ApplicationUser>>(),
            sp.GetRequiredService<RoleManager<ApplicationRole>>(),
            new StubHostEnvironment { EnvironmentName = Environments.Production },
            sp.GetRequiredService<TeacherDevSeeder>());

        var result = await seeder.SeedStudentAsync();

        Assert.Equal(1, result.ExitCode);
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await userManager.FindByEmailAsync(StudentDevSeeder.DefaultEmail));
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "URGuru.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
