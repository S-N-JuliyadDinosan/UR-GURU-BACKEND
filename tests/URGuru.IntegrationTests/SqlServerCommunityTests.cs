using System;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using URGuru.Api.Community;
using URGuru.Api.Persistence;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Community.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class SqlServerCommunityTests
{
    private sealed class InduceFailureInterceptor : SaveChangesInterceptor
    {
        public bool ShouldFail { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (ShouldFail && eventData.Context?.ChangeTracker.Entries<AuditLog>().Any() == true)
            {
                throw new InvalidOperationException("Induced persistence failure during moderation transaction.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static void SetAuth(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static async Task<(ApplicationUser User, string Token)> CreateUserWithRoleAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        string email,
        string role,
        string fullName,
        bool isTeacherApproved = false)
    {
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                FullName = fullName,
                EmailConfirmed = true,
                IsActive = true,
                SecurityStamp = Guid.NewGuid().ToString()
            };
            var createResult = await userManager.CreateAsync(user, "Valid!Pass123");
            Assert.True(createResult.Succeeded);
            var roleResult = await userManager.AddToRoleAsync(user, role);
            Assert.True(roleResult.Succeeded);

            if (role == UserRoles.Teacher)
            {
                db.TeacherProfiles.Add(new TeacherProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    NicNumber = "198512345678",
                    Headline = "Teacher Headline",
                    VerificationStatus = isTeacherApproved ? VerificationStatus.Approved : VerificationStatus.Pending,
                    DateOfBirth = new DateOnly(1985, 5, 12),
                    ContactNumber = "+94771234567",
                    DistrictCity = "Colombo"
                });
            }
            else if (role == UserRoles.Student)
            {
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
            }

            await db.SaveChangesAsync();
        }

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        return (null!, token.AccessToken);
    }

    private static async Task<Subject> SeedSubjectAsync(AuthFlowTests.AuthHost host)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        // Migrations already seed Biology; reuse it so the SQL unique code index
        // is respected and the tests also verify the migrated catalog fixture.
        return await db.Subjects.AsNoTracking()
            .SingleAsync(subject => subject.Code == "BIO" && subject.IsActive);
    }

    [SqlServerFact]
    public async Task Migrations_and_filtered_unique_indexes_enforced_concurrently_on_sql_server()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("URGURU_TEST_SQLSERVER"))
        {
            InitialCatalog = "URGuru_CommunityTests_" + Guid.NewGuid().ToString("N")
        };

        using var host = new AuthFlowTests.AuthHost(connection.ConnectionString);
        try
        {
            using var client = CreateClient(host);

            // 1. Verify all migrations (including M017_ForumReportDuplicateIndexes) applied cleanly
            using (var scope = host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.False(db.Database.HasPendingModelChanges());
            }

            var subject = await SeedSubjectAsync(host);
            var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "sql-student@example.test", UserRoles.Student, "Sql Student");
            SetAuth(client, studentToken);

            var postRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "SQL Post", "Post Content"));
            Assert.Equal(HttpStatusCode.Created, postRes.StatusCode);
            var post = (await postRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

            var commentRes = await client.PostAsJsonAsync($"/api/v1/community/posts/{post.Id}/comments", new CreateForumCommentRequest("SQL Comment", null));
            Assert.Equal(HttpStatusCode.Created, commentRes.StatusCode);
            var comment = (await commentRes.Content.ReadFromJsonAsync<ForumCommentResponse>())!;

            // 2. Test concurrent duplicate reports on ForumPost (IX_ForumReports_ReportedByUserId_ForumPostId)
            var postReportReq = new CreateForumReportRequest(post.Id, null, "Duplicate post report test");
            var postResponses = await Task.WhenAll(
                client.PostAsJsonAsync("/api/v1/community/reports", postReportReq),
                client.PostAsJsonAsync("/api/v1/community/reports", postReportReq));

            // Exactly one succeeds with 201 Created, the concurrent one is caught by SQL Server unique index and returns 409 Conflict
            Assert.Single(postResponses, r => r.StatusCode == HttpStatusCode.Created);
            Assert.Single(postResponses, r => r.StatusCode == HttpStatusCode.Conflict);
            foreach (var r in postResponses) r.Dispose();

            // 3. Test concurrent duplicate reports on ForumComment (IX_ForumReports_ReportedByUserId_ForumCommentId)
            var commentReportReq = new CreateForumReportRequest(null, comment.Id, "Duplicate comment report test");
            var commentResponses = await Task.WhenAll(
                client.PostAsJsonAsync("/api/v1/community/reports", commentReportReq),
                client.PostAsJsonAsync("/api/v1/community/reports", commentReportReq));

            // Exactly one succeeds with 201 Created, the concurrent one is caught by SQL Server unique index and returns 409 Conflict
            Assert.Single(commentResponses, r => r.StatusCode == HttpStatusCode.Created);
            Assert.Single(commentResponses, r => r.StatusCode == HttpStatusCode.Conflict);
            foreach (var r in commentResponses) r.Dispose();

            // 4. Verify in DB that only exactly 1 report for post and 1 report for comment exist
            using (var scope = host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
                Assert.Equal(1, await db.ForumReports.CountAsync(r => r.ForumPostId == post.Id));
                Assert.Equal(1, await db.ForumReports.CountAsync(r => r.ForumCommentId == comment.Id));
            }
        }
        finally
        {
            using var scope = host.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<URGuruDbContext>().Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task Moderation_atomicity_with_induced_persistence_failure_rolls_back_all_changes()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("URGURU_TEST_SQLSERVER"))
        {
            InitialCatalog = "URGuru_CommunityTests_" + Guid.NewGuid().ToString("N")
        };

        var interceptor = new InduceFailureInterceptor();

        using var host = new AuthFlowTests.AuthHost(connection.ConnectionString, services =>
        {
            services.RemoveAll<DbContextOptions<URGuruDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<URGuruDbContext>>();
            services.AddDbContext<URGuruDbContext>(options =>
            {
                options.UseSqlServer(connection.ConnectionString);
                options.AddInterceptors(interceptor);
            });
        });

        try
        {
            using var client = CreateClient(host);

            var subject = await SeedSubjectAsync(host);
            var (_, studentToken) = await CreateUserWithRoleAsync(host, client, "atomicity-student@example.test", UserRoles.Student, "Student");
            var (_, adminToken) = await CreateUserWithRoleAsync(host, client, "atomicity-admin@example.test", UserRoles.Admin, "Admin");

            // Student posts content
            SetAuth(client, studentToken);
            var postRes = await client.PostAsJsonAsync("/api/v1/community/posts", new CreateForumPostRequest(subject.Id, "Rollback Post", "Content"));
            Assert.Equal(HttpStatusCode.Created, postRes.StatusCode);
            var post = (await postRes.Content.ReadFromJsonAsync<ForumPostSummaryResponse>())!;

            // Student reports the post
            var reportRes = await client.PostAsJsonAsync("/api/v1/community/reports", new CreateForumReportRequest(post.Id, null, "Needs moderation"));
            Assert.Equal(HttpStatusCode.Created, reportRes.StatusCode);
            var report = (await reportRes.Content.ReadFromJsonAsync<ForumReportResponse>())!;

            // Induce persistence failure during moderation transaction
            interceptor.ShouldFail = true;

            SetAuth(client, adminToken);
            var modRes = await client.PatchAsJsonAsync($"/api/v1/admin/community/content/{post.Id}/status?contentType=post",
                new UpdateContentStatusRequest(ForumStatus.Hidden, "Spam moderation"));

            // Must fail due to induced failure in transaction
            Assert.Equal(HttpStatusCode.InternalServerError, modRes.StatusCode);

            // Verify in database that ALL changes rolled back:
            // 1. Post status remains Active (not Hidden)
            // 2. Report status remains Pending (not Actioned)
            // 3. No AuditLog committed
            using (var scope = host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
                var postDb = await db.ForumPosts.SingleAsync(p => p.Id == post.Id);
                Assert.Equal(ForumStatus.Active, postDb.Status);

                var reportDb = await db.ForumReports.SingleAsync(r => r.Id == report.ReportId);
                Assert.Equal(ForumReportStatus.Pending, reportDb.Status);

                var auditExists = await db.AuditLogs.AnyAsync(a => a.EntityId == post.Id.ToString());
                Assert.False(auditExists);
            }

            // Remove failure condition and verify moderation completes cleanly
            interceptor.ShouldFail = false;
            var successModRes = await client.PatchAsJsonAsync($"/api/v1/admin/community/content/{post.Id}/status?contentType=post",
                new UpdateContentStatusRequest(ForumStatus.Hidden, "Spam moderation completed"));
            Assert.Equal(HttpStatusCode.OK, successModRes.StatusCode);

            // Verify now all 3 are committed atomically
            using (var scope = host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
                var postDb = await db.ForumPosts.SingleAsync(p => p.Id == post.Id);
                Assert.Equal(ForumStatus.Hidden, postDb.Status);

                var reportDb = await db.ForumReports.SingleAsync(r => r.Id == report.ReportId);
                Assert.Equal(ForumReportStatus.Actioned, reportDb.Status);

                var auditDb = await db.AuditLogs.SingleAsync(a => a.EntityId == post.Id.ToString());
                Assert.Equal("Community.ModerateContent", auditDb.ActionType);
            }
        }
        finally
        {
            using var scope = host.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<URGuruDbContext>().Database.EnsureDeletedAsync();
        }
    }
}
