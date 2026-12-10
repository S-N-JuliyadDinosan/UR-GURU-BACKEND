using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Identity;
using URGuru.Api.Notifications;
using URGuru.Api.Persistence;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Notifications.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class NotificationTests
{
    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static void SetAuth(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static async Task<(ApplicationUser User, string Token)> CreateUserWithRoleAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        string email,
        string role,
        string fullName)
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

            if (role == UserRoles.Student)
            {
                db.StudentProfiles.Add(new StudentProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    Grade = 12,
                    Medium = "Tamil"
                });
            }
            else if (role == UserRoles.Teacher)
            {
                db.TeacherProfiles.Add(new TeacherProfile
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    NicNumber = "198512345678",
                    Headline = "Teacher Headline",
                    VerificationStatus = VerificationStatus.Approved,
                    DateOfBirth = new DateOnly(1985, 5, 12),
                    ContactNumber = "+94771234567",
                    DistrictCity = "Colombo"
                });
            }

            await db.SaveChangesAsync();
        }

        var token = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        return (null!, token.AccessToken);
    }

    private static async Task<Notification> SeedNotificationAsync(
        AuthFlowTests.AuthHost host,
        Guid userId,
        string title = "Test Notification",
        string message = "This is a test notification message.",
        string type = "system.alert",
        string? relatedEntityType = null,
        Guid? relatedEntityId = null,
        bool isRead = false,
        DateTimeOffset? createdAtUtc = null,
        DateTimeOffset? readAtUtc = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var notification = new Notification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Type = type,
            Title = title,
            Message = message,
            RelatedEntityType = relatedEntityType,
            RelatedEntityId = relatedEntityId,
            IsRead = isRead,
            CreatedAtUtc = createdAtUtc ?? DateTimeOffset.UtcNow,
            ReadAtUtc = readAtUtc
        };

        db.Notifications.Add(notification);
        await db.SaveChangesAsync();
        return notification;
    }

    // 1. Anonymous access rejection for all three routes
    [Fact]
    public async Task Anonymous_access_rejected_for_all_notification_routes()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var dummyId = Guid.NewGuid();

        var listRes = await client.GetAsync("/api/v1/notifications");
        Assert.Equal(HttpStatusCode.Unauthorized, listRes.StatusCode);

        var countRes = await client.GetAsync("/api/v1/notifications/unread-count");
        Assert.Equal(HttpStatusCode.Unauthorized, countRes.StatusCode);

        var readRes = await client.PatchAsync($"/api/v1/notifications/{dummyId}/read", null);
        Assert.Equal(HttpStatusCode.Unauthorized, readRes.StatusCode);
    }

    // 2. Valid access for existing authenticated roles (Student, Teacher, Admin)
    [Fact]
    public async Task Valid_access_for_existing_authenticated_roles()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var roles = new[] { UserRoles.Student, UserRoles.Teacher, UserRoles.Admin };
        foreach (var role in roles)
        {
            var email = $"{role.ToLowerInvariant()}@example.test";
            var (_, token) = await CreateUserWithRoleAsync(host, client, email, role, $"{role} User");
            SetAuth(client, token);

            var listRes = await client.GetAsync("/api/v1/notifications");
            Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);

            var countRes = await client.GetAsync("/api/v1/notifications/unread-count");
            Assert.Equal(HttpStatusCode.OK, countRes.StatusCode);
            var countDto = await countRes.Content.ReadFromJsonAsync<UnreadCountResponse>();
            Assert.NotNull(countDto);
            Assert.Equal(0, countDto.UnreadCount);
        }
    }

    // 3. Rejection of inactive or suspended accounts through existing auth behavior
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rejection_of_inactive_or_suspended_accounts(bool suspended)
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        // Start with a real valid session, then change account state. An arbitrary
        // self-signed JWT would only test invalid credentials, not suspension.
        var (_, token) = await CreateUserWithRoleAsync(host, client,
            "restricted@example.test", UserRoles.Student, "Restricted User");
        SetAuth(client, token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/notifications")).StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var user = await db.Users.SingleAsync(user => user.Email == "restricted@example.test");
            if (suspended) user.SuspendedAtUtc = host.Clock.GetUtcNow();
            else user.IsActive = false;
            await db.SaveChangesAsync();
        }

        var listRes = await client.GetAsync("/api/v1/notifications");
        Assert.Equal(HttpStatusCode.Unauthorized, listRes.StatusCode);

        var countRes = await client.GetAsync("/api/v1/notifications/unread-count");
        Assert.Equal(HttpStatusCode.Unauthorized, countRes.StatusCode);

        var readRes = await client.PatchAsync($"/api/v1/notifications/{Guid.NewGuid()}/read", null);
        Assert.Equal(HttpStatusCode.Unauthorized, readRes.StatusCode);
    }

    // 4. Empty notification list and zero unread count
    [Fact]
    public async Task Empty_notification_list_and_zero_unread_count()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, token) = await CreateUserWithRoleAsync(host, client, "empty@example.test", UserRoles.Student, "Empty User");
        SetAuth(client, token);

        var listRes = await client.GetAsync("/api/v1/notifications");
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        var paged = await listRes.Content.ReadFromJsonAsync<NotificationPagedResult<NotificationResponse>>();
        Assert.NotNull(paged);
        Assert.Empty(paged.Items);
        Assert.Equal(1, paged.Page);
        Assert.Equal(20, paged.PageSize);
        Assert.Equal(0, paged.TotalCount);
        Assert.Equal(0, paged.TotalPages);

        var countRes = await client.GetAsync("/api/v1/notifications/unread-count");
        Assert.Equal(HttpStatusCode.OK, countRes.StatusCode);
        var count = await countRes.Content.ReadFromJsonAsync<UnreadCountResponse>();
        Assert.NotNull(count);
        Assert.Equal(0, count.UnreadCount);
    }

    // 5. Strict user isolation for list, count and mark-read
    [Fact]
    public async Task Strict_user_isolation_for_list_count_and_mark_read()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, tokenA) = await CreateUserWithRoleAsync(host, client, "usera@example.test", UserRoles.Student, "User A");
        var (_, tokenB) = await CreateUserWithRoleAsync(host, client, "userb@example.test", UserRoles.Student, "User B");

        Guid userAId, userBId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            userAId = (await db.Users.SingleAsync(u => u.Email == "usera@example.test")).Id;
            userBId = (await db.Users.SingleAsync(u => u.Email == "userb@example.test")).Id;
        }

        // User A: 2 unread, 1 read
        await SeedNotificationAsync(host, userAId, title: "A1 Unread", isRead: false);
        await SeedNotificationAsync(host, userAId, title: "A2 Unread", isRead: false);
        await SeedNotificationAsync(host, userAId, title: "A3 Read", isRead: true);

        // User B: 1 unread, 1 read
        var notifB1 = await SeedNotificationAsync(host, userBId, title: "B1 Unread", isRead: false);
        await SeedNotificationAsync(host, userBId, title: "B2 Read", isRead: true);

        // Verify User A feed & unread count
        SetAuth(client, tokenA);
        var listARes = await client.GetAsync("/api/v1/notifications");
        var listA = await listARes.Content.ReadFromJsonAsync<NotificationPagedResult<NotificationResponse>>();
        Assert.NotNull(listA);
        Assert.Equal(3, listA.TotalCount);
        Assert.All(listA.Items, item => Assert.StartsWith("A", item.Title));

        var countARes = await client.GetAsync("/api/v1/notifications/unread-count");
        var countA = await countARes.Content.ReadFromJsonAsync<UnreadCountResponse>();
        Assert.NotNull(countA);
        Assert.Equal(2, countA.UnreadCount);

        // Verify User B feed & unread count
        SetAuth(client, tokenB);
        var listBRes = await client.GetAsync("/api/v1/notifications");
        var listB = await listBRes.Content.ReadFromJsonAsync<NotificationPagedResult<NotificationResponse>>();
        Assert.NotNull(listB);
        Assert.Equal(2, listB.TotalCount);
        Assert.All(listB.Items, item => Assert.StartsWith("B", item.Title));

        var countBRes = await client.GetAsync("/api/v1/notifications/unread-count");
        var countB = await countBRes.Content.ReadFromJsonAsync<UnreadCountResponse>();
        Assert.NotNull(countB);
        Assert.Equal(1, countB.UnreadCount);

        // User A attempts to mark User B's notification read -> 404 Not Found
        SetAuth(client, tokenA);
        var unauthorizedReadRes = await client.PatchAsync($"/api/v1/notifications/{notifB1.Id}/read", null);
        Assert.Equal(HttpStatusCode.NotFound, unauthorizedReadRes.StatusCode);

        // Verify User B's notification remains unread
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var bInDb = await db.Notifications.SingleAsync(n => n.Id == notifB1.Id);
            Assert.False(bInDb.IsRead);
            Assert.Null(bInDb.ReadAtUtc);
        }
    }

    // 6. IsRead filtering
    [Fact]
    public async Task IsRead_filtering()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, token) = await CreateUserWithRoleAsync(host, client, "filter@example.test", UserRoles.Student, "Filter User");
        Guid userId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            userId = (await db.Users.SingleAsync(u => u.Email == "filter@example.test")).Id;
        }

        await SeedNotificationAsync(host, userId, title: "Unread 1", isRead: false);
        await SeedNotificationAsync(host, userId, title: "Unread 2", isRead: false);
        await SeedNotificationAsync(host, userId, title: "Unread 3", isRead: false);
        await SeedNotificationAsync(host, userId, title: "Read 1", isRead: true);
        await SeedNotificationAsync(host, userId, title: "Read 2", isRead: true);

        SetAuth(client, token);

        // Filter isRead=false: expect 3
        var unreadRes = await client.GetAsync("/api/v1/notifications?isRead=false");
        Assert.Equal(HttpStatusCode.OK, unreadRes.StatusCode);
        var unreadPage = await unreadRes.Content.ReadFromJsonAsync<NotificationPagedResult<NotificationResponse>>();
        Assert.NotNull(unreadPage);
        Assert.Equal(3, unreadPage.TotalCount);
        Assert.All(unreadPage.Items, n => Assert.False(n.IsRead));

        // Filter isRead=true: expect 2
        var readRes = await client.GetAsync("/api/v1/notifications?isRead=true");
        Assert.Equal(HttpStatusCode.OK, readRes.StatusCode);
        var readPage = await readRes.Content.ReadFromJsonAsync<NotificationPagedResult<NotificationResponse>>();
        Assert.NotNull(readPage);
        Assert.Equal(2, readPage.TotalCount);
        Assert.All(readPage.Items, n => Assert.True(n.IsRead));

        // No filter: expect 5
        var allRes = await client.GetAsync("/api/v1/notifications");
        Assert.Equal(HttpStatusCode.OK, allRes.StatusCode);
        var allPage = await allRes.Content.ReadFromJsonAsync<NotificationPagedResult<NotificationResponse>>();
        Assert.NotNull(allPage);
        Assert.Equal(5, allPage.TotalCount);
    }

    // 7. Pagination defaults, maximums, invalid inputs and deterministic ordering
    [Fact]
    public async Task Pagination_defaults_maximums_invalid_inputs_and_deterministic_ordering()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, token) = await CreateUserWithRoleAsync(host, client, "paging@example.test", UserRoles.Student, "Paging User");
        Guid userId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            userId = (await db.Users.SingleAsync(u => u.Email == "paging@example.test")).Id;
        }

        var baseTime = new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);
        for (int i = 1; i <= 5; i++)
        {
            await SeedNotificationAsync(host, userId, title: $"Notification {i}", createdAtUtc: baseTime.AddMinutes(i));
        }

        SetAuth(client, token);

        // Default pagination: page=1, pageSize=20. Ordered newest first (Notification 5 down to 1)
        var defaultRes = await client.GetAsync("/api/v1/notifications");
        Assert.Equal(HttpStatusCode.OK, defaultRes.StatusCode);
        var defaultPage = await defaultRes.Content.ReadFromJsonAsync<NotificationPagedResult<NotificationResponse>>();
        Assert.NotNull(defaultPage);
        Assert.Equal(1, defaultPage.Page);
        Assert.Equal(20, defaultPage.PageSize);
        Assert.Equal(5, defaultPage.TotalCount);
        Assert.Equal("Notification 5", defaultPage.Items[0].Title);
        Assert.Equal("Notification 4", defaultPage.Items[1].Title);

        // Page 1 with pageSize=2
        var p1Res = await client.GetAsync("/api/v1/notifications?page=1&pageSize=2");
        var p1 = await p1Res.Content.ReadFromJsonAsync<NotificationPagedResult<NotificationResponse>>();
        Assert.NotNull(p1);
        Assert.Equal(2, p1.Items.Count);
        Assert.Equal("Notification 5", p1.Items[0].Title);
        Assert.Equal("Notification 4", p1.Items[1].Title);

        // Page 2 with pageSize=2
        var p2Res = await client.GetAsync("/api/v1/notifications?page=2&pageSize=2");
        var p2 = await p2Res.Content.ReadFromJsonAsync<NotificationPagedResult<NotificationResponse>>();
        Assert.NotNull(p2);
        Assert.Equal(2, p2.Items.Count);
        Assert.Equal("Notification 3", p2.Items[0].Title);
        Assert.Equal("Notification 2", p2.Items[1].Title);

        // Page 3 with pageSize=2
        var p3Res = await client.GetAsync("/api/v1/notifications?page=3&pageSize=2");
        var p3 = await p3Res.Content.ReadFromJsonAsync<NotificationPagedResult<NotificationResponse>>();
        Assert.NotNull(p3);
        Assert.Single(p3.Items);
        Assert.Equal("Notification 1", p3.Items[0].Title);

        // Invalid page inputs
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/notifications?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/notifications?page=-1")).StatusCode);

        // Invalid pageSize inputs
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/notifications?pageSize=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/notifications?pageSize=-1")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/notifications?pageSize=101")).StatusCode);

        // Overflow page index
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/notifications?page={int.MaxValue}&pageSize=100")).StatusCode);
    }

    // 8. Response privacy and no-store headers
    [Fact]
    public async Task Response_privacy_and_no_store_headers()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, token) = await CreateUserWithRoleAsync(host, client, "privacy@example.test", UserRoles.Student, "Privacy User");
        Guid userId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            userId = (await db.Users.SingleAsync(u => u.Email == "privacy@example.test")).Id;
        }

        var relatedId = Guid.NewGuid();
        var notif = await SeedNotificationAsync(host, userId, title: "Secret Notification", message: "Sensitive content here.",
            relatedEntityType: "ClassBatch", relatedEntityId: relatedId);

        SetAuth(client, token);

        // Verify headers on list endpoint
        var listRes = await client.GetAsync("/api/v1/notifications");
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        Assert.True(listRes.Headers.CacheControl?.NoStore);
        Assert.Contains("no-cache", listRes.Headers.GetValues("Pragma").FirstOrDefault() ?? "");

        var rawListJson = await listRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain(userId.ToString(), rawListJson);
        Assert.DoesNotContain("privacy@example.test", rawListJson);
        Assert.DoesNotContain("PasswordHash", rawListJson);
        Assert.DoesNotContain("SecurityStamp", rawListJson);
        Assert.DoesNotContain("userId", rawListJson, StringComparison.OrdinalIgnoreCase);

        // Verify headers on unread-count endpoint
        var countRes = await client.GetAsync("/api/v1/notifications/unread-count");
        Assert.Equal(HttpStatusCode.OK, countRes.StatusCode);
        Assert.True(countRes.Headers.CacheControl?.NoStore);

        // Verify headers on mark-read endpoint
        var readRes = await client.PatchAsync($"/api/v1/notifications/{notif.Id}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, readRes.StatusCode);
        Assert.True(readRes.Headers.CacheControl?.NoStore);
    }

    // 9. Mark-read persists status and timestamp and updates unread count
    [Fact]
    public async Task Mark_read_persists_status_timestamp_and_updates_unread_count()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, token) = await CreateUserWithRoleAsync(host, client, "markread@example.test", UserRoles.Student, "MarkRead User");
        Guid userId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            userId = (await db.Users.SingleAsync(u => u.Email == "markread@example.test")).Id;
        }

        var expectedTime = new DateTimeOffset(2026, 11, 29, 14, 30, 0, TimeSpan.Zero);
        host.Clock.Advance(expectedTime - host.Clock.GetUtcNow());

        var notif = await SeedNotificationAsync(host, userId, title: "Unread Alert", isRead: false);

        SetAuth(client, token);

        // Verify initial unread count is 1
        var c1 = await (await client.GetAsync("/api/v1/notifications/unread-count")).Content.ReadFromJsonAsync<UnreadCountResponse>();
        Assert.Equal(1, c1!.UnreadCount);

        // Call mark-read
        var patchRes = await client.PatchAsync($"/api/v1/notifications/{notif.Id}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, patchRes.StatusCode);

        // Verify unread count becomes 0
        var c2 = await (await client.GetAsync("/api/v1/notifications/unread-count")).Content.ReadFromJsonAsync<UnreadCountResponse>();
        Assert.Equal(0, c2!.UnreadCount);

        // Verify in DB that IsRead=true and ReadAtUtc is set to controllable clock time
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var inDb = await db.Notifications.SingleAsync(n => n.Id == notif.Id);
            Assert.True(inDb.IsRead);
            Assert.Equal(expectedTime, inDb.ReadAtUtc);
        }
    }

    // 10. Repeated mark-read preserves the first timestamp
    [Fact]
    public async Task Repeated_mark_read_preserves_first_timestamp()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, token) = await CreateUserWithRoleAsync(host, client, "repeat@example.test", UserRoles.Student, "Repeat User");
        Guid userId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            userId = (await db.Users.SingleAsync(u => u.Email == "repeat@example.test")).Id;
        }

        var time1 = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
        host.Clock.Advance(time1 - host.Clock.GetUtcNow());

        var notif = await SeedNotificationAsync(host, userId, title: "First Read Alert", isRead: false);
        SetAuth(client, token);

        // First mark-read at Time 1
        var patch1 = await client.PatchAsync($"/api/v1/notifications/{notif.Id}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, patch1.StatusCode);

        // Advance clock by 3 hours
        host.Clock.Advance(TimeSpan.FromHours(3));
        var time2 = host.Clock.GetUtcNow();
        Assert.True(time2 > time1);

        // Repeated mark-read at Time 2
        var patch2 = await client.PatchAsync($"/api/v1/notifications/{notif.Id}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, patch2.StatusCode);

        // Verify ReadAtUtc remains Time 1
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var inDb = await db.Notifications.SingleAsync(n => n.Id == notif.Id);
            Assert.True(inDb.IsRead);
            Assert.Equal(time1, inDb.ReadAtUtc);
        }
    }

    // 11. Missing, foreign-owned and invalid notification IDs
    [Fact]
    public async Task Missing_foreign_owned_and_invalid_notification_ids()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, tokenA) = await CreateUserWithRoleAsync(host, client, "user-missing-a@example.test", UserRoles.Student, "User A");
        var (_, tokenB) = await CreateUserWithRoleAsync(host, client, "user-missing-b@example.test", UserRoles.Student, "User B");

        Guid userBId;
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            userBId = (await db.Users.SingleAsync(u => u.Email == "user-missing-b@example.test")).Id;
        }

        var notifB = await SeedNotificationAsync(host, userBId, title: "B Alert");

        SetAuth(client, tokenA);

        // Non-existent random Guid -> 404 Not Found
        var missingRes = await client.PatchAsync($"/api/v1/notifications/{Guid.NewGuid()}/read", null);
        Assert.Equal(HttpStatusCode.NotFound, missingRes.StatusCode);

        // Belongs to User B -> Uniform 404 Not Found
        var foreignRes = await client.PatchAsync($"/api/v1/notifications/{notifB.Id}/read", null);
        Assert.Equal(HttpStatusCode.NotFound, foreignRes.StatusCode);

        // Invalid non-guid route -> 404 Not Found
        var invalidRes = await client.PatchAsync("/api/v1/notifications/not-a-guid/read", null);
        Assert.Equal(HttpStatusCode.NotFound, invalidRes.StatusCode);

        // Empty Guid -> 400 Bad Request or 404
        var emptyGuidRes = await client.PatchAsync($"/api/v1/notifications/{Guid.Empty}/read", null);
        Assert.True(emptyGuidRes.StatusCode == HttpStatusCode.BadRequest || emptyGuidRes.StatusCode == HttpStatusCode.NotFound);
    }
}
