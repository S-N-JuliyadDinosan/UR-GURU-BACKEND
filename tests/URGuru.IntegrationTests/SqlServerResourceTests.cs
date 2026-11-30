using System;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Persistence;
using URGuru.Api.Resources;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.LearningResources.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class SqlServerResourceTests
{
    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static void SetAuth(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    [SqlServerFact]
    public async Task Concurrent_conflicting_status_transitions_on_sql_server_guarantee_single_winner()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("URGURU_TEST_SQLSERVER"))
        {
            InitialCatalog = "URGuru_ResourceTests_" + Guid.NewGuid().ToString("N")
        };

        using var host = new AuthFlowTests.AuthHost(connection.ConnectionString);
        try
        {
            using var client = CreateClient(host);

            Guid teacherUserId;
            var classId = Guid.NewGuid();
            var materialId = Guid.NewGuid();

            using (var scope = host.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

                Assert.Empty(await db.Database.GetPendingMigrationsAsync());

                var teacherUser = new ApplicationUser
                {
                    Id = Guid.NewGuid(),
                    UserName = "sql-teacher@example.test",
                    Email = "sql-teacher@example.test",
                    FullName = "SQL Teacher",
                    EmailConfirmed = true,
                    IsActive = true,
                    SecurityStamp = Guid.NewGuid().ToString()
                };
                Assert.True((await userManager.CreateAsync(teacherUser, "Valid!Pass123")).Succeeded);
                Assert.True((await userManager.AddToRoleAsync(teacherUser, UserRoles.Teacher)).Succeeded);

                var teacherProfile = new TeacherProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = teacherUser.Id,
                    VerificationStatus = VerificationStatus.Approved
                };
                db.TeacherProfiles.Add(teacherProfile);

                var classOffering = new ClassOffering
                {
                    Id = classId,
                    TeacherProfileId = teacherProfile.Id,
                    Title = "SQL Server Concurrency Class",
                    Grade = 12,
                    Status = ClassStatus.Published
                };
                db.ClassOfferings.Add(classOffering);

                db.LearningMaterials.Add(new LearningMaterial
                {
                    Id = materialId,
                    ClassOfferingId = classId,
                    UploadedByTeacherId = teacherProfile.Id,
                    Title = "Concurrency Note",
                    Description = "Testing atomic ExecuteUpdateAsync",
                    OriginalFileName = "note.pdf",
                    ContentType = "application/pdf",
                    FileSizeBytes = 1024,
                    SecureStorageKey = $"materials/{materialId:N}/test.pdf",
                    Status = LearningMaterialStatus.Active,
                    CreatedAtUtc = DateTimeOffset.UtcNow
                });

                teacherUserId = teacherUser.Id;
                await db.SaveChangesAsync();
            }

            var token = await AuthFlowTests.Login(client, "sql-teacher@example.test", "Valid!Pass123");
            SetAuth(client, token.AccessToken);

            var path = $"/api/v1/teacher/materials/{materialId}/status";

            // Fire concurrent conflicting requests: one asks to Archive, the other to Withdraw
            var responses = await Task.WhenAll(
                client.PatchAsJsonAsync(path, new MaterialStatusRequest("Archived")),
                client.PatchAsJsonAsync(path, new MaterialStatusRequest("Withdrawn")));

            var statusCodes = responses.Select(r => r.StatusCode).ToList();
            Assert.Contains(HttpStatusCode.NoContent, statusCodes);
            Assert.Contains(HttpStatusCode.Conflict, statusCodes);

            // Verify in SQL Server that database state reflects the winning transition
            using (var scope = host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
                var inDb = await db.LearningMaterials.SingleAsync(m => m.Id == materialId);
                Assert.NotEqual(LearningMaterialStatus.Active, inDb.Status);
                Assert.NotNull(inDb.WithdrawnAtUtc);
            }
        }
        finally
        {
            using var scope = host.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<URGuruDbContext>().Database.EnsureDeletedAsync();
        }
    }
}
