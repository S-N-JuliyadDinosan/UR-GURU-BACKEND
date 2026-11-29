using System;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Persistence;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Notifications.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class SqlServerNotificationTests
{
    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static void SetAuth(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    [SqlServerFact]
    public async Task Concurrent_mark_read_calls_on_sql_server_preserve_consistent_timestamp()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("URGURU_TEST_SQLSERVER"))
        {
            InitialCatalog = "URGuru_NotificationTests_" + Guid.NewGuid().ToString("N")
        };

        using var host = new AuthFlowTests.AuthHost(connection.ConnectionString);
        try
        {
            using var client = CreateClient(host);

            Guid userId;
            using (var scope = host.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

                Assert.Empty(await db.Database.GetPendingMigrationsAsync());

                var user = new ApplicationUser
                {
                    Id = Guid.NewGuid(),
                    UserName = "sql-notif@example.test",
                    Email = "sql-notif@example.test",
                    FullName = "SQL Notif User",
                    EmailConfirmed = true,
                    IsActive = true,
                    SecurityStamp = Guid.NewGuid().ToString()
                };
                var createResult = await userManager.CreateAsync(user, "Valid!Pass123");
                Assert.True(createResult.Succeeded);
                var roleResult = await userManager.AddToRoleAsync(user, UserRoles.Student);
                Assert.True(roleResult.Succeeded);

                var streamId = await db.Streams
                    .Where(stream => stream.Code == "BIO" && stream.IsActive)
                    .Select(stream => stream.Id)
                    .SingleAsync();

                db.StudentProfiles.Add(new StudentProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    StreamId = streamId,
                    Grade = 12,
                    Medium = "Tamil"
                });

                userId = user.Id;
                await db.SaveChangesAsync();
            }

            var token = await AuthFlowTests.Login(client, "sql-notif@example.test", "Valid!Pass123");
            SetAuth(client, token.AccessToken);

            var notifId = Guid.NewGuid();
            using (var scope = host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
                db.Notifications.Add(new Notification
                {
                    Id = notifId,
                    UserId = userId,
                    Type = "system.alert",
                    Title = "Concurrent Test Notification",
                    Message = "Testing concurrent mark-read on SQL Server.",
                    IsRead = false,
                    CreatedAtUtc = DateTimeOffset.UtcNow
                });
                await db.SaveChangesAsync();
            }

            // Two concurrent mark-read requests for the same unread notification
            var responses = await Task.WhenAll(
                client.PatchAsync($"/api/v1/notifications/{notifId}/read", null),
                client.PatchAsync($"/api/v1/notifications/{notifId}/read", null));

            // Both should return 204 NoContent without deadlock or concurrency exception
            foreach (var r in responses)
            {
                Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
                r.Dispose();
            }

            // Verify in SQL Server that notification is read and has a valid timestamp
            using (var scope = host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
                var inDb = await db.Notifications.SingleAsync(n => n.Id == notifId);
                Assert.True(inDb.IsRead);
                Assert.NotNull(inDb.ReadAtUtc);
            }
        }
        finally
        {
            using var scope = host.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<URGuruDbContext>().Database.EnsureDeletedAsync();
        }
    }
}
