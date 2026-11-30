using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.Sandbox;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

/// <summary>Shared arrange helpers for the MVP module tests (payments, live, XACT, admin, community).</summary>
internal sealed class MvpTestKit : IDisposable
{
    public static readonly Guid ChemistryId = Guid.Parse("66666666-6666-6666-6666-666666666662");
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static int _nic = 100000;

    public AuthFlowTests.AuthHost Host { get; } = new();
    public HttpClient Anonymous { get; }

    public MvpTestKit() => Anonymous = NewClient();

    public HttpClient NewClient() => Host.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    public DateTimeOffset Now => Host.Clock.GetUtcNow();

    public async Task<T> Db<T>(Func<URGuruDbContext, Task<T>> action)
    {
        using var scope = Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var result = await action(db);
        await db.SaveChangesAsync();
        return result;
    }

    public async Task<HttpClient> Authed(string email, string password = "Valid!Pass123")
    {
        var client = NewClient();
        var token = await AuthFlowTests.Login(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return client;
    }

    public async Task<(HttpClient Client, Guid StudentProfileId, Guid UserId)> Student(string email)
    {
        await AuthFlowTests.RegisterAndVerify(Anonymous, Host, email);
        var ids = await Db(async db =>
        {
            var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
            return (await db.StudentProfiles.Where(s => s.UserId == userId).Select(s => s.Id).SingleAsync(), userId);
        });
        return (await Authed(email), ids.Item1, ids.userId);
    }

    public async Task<(HttpClient Client, Guid TeacherProfileId, Guid UserId)> ApprovedTeacher(string email)
    {
        var nic = $"91{Interlocked.Increment(ref _nic):0000000}V";
        Assert.True((await Anonymous.PostAsJsonAsync("/api/v1/auth/register/teacher",
            new RegisterTeacherRequest(email, "Valid!Pass123", "Teacher " + email.Split('@')[0], nic, "Teacher")))
            .IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Anonymous.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, Host.Email.VerificationToken!))).StatusCode);
        var ids = await Db(async db =>
        {
            var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
            var teacher = await db.TeacherProfiles.SingleAsync(t => t.UserId == userId);
            teacher.VerificationStatus = VerificationStatus.Approved;
            teacher.ApplicationStage = "Approved";
            return (teacher.Id, userId);
        });
        return (await Authed(email), ids.Item1, ids.userId);
    }

    public async Task<(HttpClient Client, Guid UserId)> Admin(string email = "admin@example.test")
    {
        Guid id;
        using (var scope = Host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = new ApplicationUser
            {
                Id = Guid.NewGuid(), UserName = email, Email = email, FullName = "Platform Admin",
                EmailConfirmed = true, IsActive = true, SecurityStamp = Guid.NewGuid().ToString()
            };
            Assert.True((await users.CreateAsync(admin, "Admin!Pass123")).Succeeded);
            Assert.True((await users.AddToRoleAsync(admin, UserRoles.Admin)).Succeeded);
            id = admin.Id;
        }
        return (await Authed(email, "Admin!Pass123"), id);
    }

    /// <summary>Published Chemistry class with one Scheduled batch (weekly Monday 16:00-18:00 for ~4 weeks).</summary>
    public Task<(Guid ClassId, Guid BatchId)> PublishedClassWithBatch(Guid teacherProfileId, int capacity = 20) =>
        Db(db =>
        {
            var today = DateOnly.FromDateTime(Now.UtcDateTime);
            var cls = new ClassOffering
            {
                Id = Guid.NewGuid(), TeacherProfileId = teacherProfileId, Title = "Chemistry Revision", Grade = 12,
                Medium = "Tamil", Status = ClassStatus.Published, Description = "Organic chemistry"
            };
            cls.ClassSubjects.Add(new ClassSubject { ClassOfferingId = cls.Id, SubjectId = ChemistryId });
            var batch = new ClassBatch
            {
                Id = Guid.NewGuid(), ClassOfferingId = cls.Id, BatchName = "Batch A", Capacity = capacity,
                Status = BatchStatus.Scheduled, StartsOn = today.AddDays(1), EndsOn = today.AddDays(29)
            };
            batch.BatchSchedules.Add(new BatchSchedule
            {
                Id = Guid.NewGuid(), BatchId = batch.Id, DayOfWeek = DayOfWeek.Monday,
                StartTime = new TimeOnly(16, 0), EndTime = new TimeOnly(18, 0), EffectiveFrom = today.AddDays(1)
            });
            cls.ClassBatches.Add(batch);
            db.ClassOfferings.Add(cls);
            return Task.FromResult((cls.Id, batch.Id));
        });

    public Task SeedPricingPolicy(Guid adminId, decimal rate = 1500m, decimal commission = 20m) => Db(db =>
    {
        db.PricingPolicies.Add(new PricingPolicy
        {
            Id = Guid.NewGuid(), HourlyRate = rate, CommissionPercentage = commission, MaximumBatchCapacity = 20,
            EffectiveFromUtc = Now.AddDays(-1), IsActive = true, CreatedByAdminId = adminId
        });
        return Task.FromResult(0);
    });

    /// <summary>Directly grants a paid, active entitlement (bypasses checkout) for tests of downstream modules.</summary>
    public Task GrantEnrollment(Guid studentProfileId, Guid batchId, Guid adminId) => Db(async db =>
    {
        var policy = await db.PricingPolicies.FirstOrDefaultAsync();
        if (policy is null)
        {
            policy = new PricingPolicy { Id = Guid.NewGuid(), HourlyRate = 1000, CommissionPercentage = 20,
                EffectiveFromUtc = Now.AddDays(-1), CreatedByAdminId = adminId };
            db.PricingPolicies.Add(policy);
        }
        var order = new Order
        {
            Id = Guid.NewGuid(), StudentId = studentProfileId, BatchId = batchId, PricingPolicyId = policy.Id,
            HourlyRateSnapshot = 1000, BillableHoursSnapshot = 8, Amount = 8000, Status = OrderStatus.Paid,
            CreatedAtUtc = Now
        };
        db.Orders.Add(order);
        db.Enrollments.Add(new Enrollment
        {
            Id = Guid.NewGuid(), StudentId = studentProfileId, BatchId = batchId, OrderId = order.Id,
            Status = EnrollmentStatus.Active, AccessStartsAtUtc = Now.AddMinutes(-1), EnrolledAtUtc = Now
        });
        return 0;
    });

    public HttpRequestMessage SignedPaymentWebhook(object body)
    {
        var raw = JsonSerializer.Serialize(body, Json);
        var gateway = (SandboxPaymentGateway)Host.Services.GetRequiredService<IPaymentGateway>();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/gateway/webhook")
        {
            Content = new StringContent(raw, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Payment-Signature", gateway.Sign(raw));
        return request;
    }

    public HttpRequestMessage SignedLiveEvent(object body)
    {
        var raw = JsonSerializer.Serialize(body, Json);
        var provider = (SandboxLiveVideoProvider)Host.Services.GetRequiredService<ILiveVideoProvider>();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/live/provider/events")
        {
            Content = new StringContent(raw, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Live-Signature", provider.Sign(raw));
        return request;
    }

    public static async Task<T> Read<T>(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {expected} but got {response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    public static async Task Expect(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {expected} but got {response.StatusCode}: {body}");
    }

    public void Dispose() => Host.Dispose();
}
