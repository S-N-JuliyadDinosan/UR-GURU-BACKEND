using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Classes;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class ClassBatchUpdateTests
{
    private static readonly Guid BiologyId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid BioSyllabusId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static StringContent CreateJson(object obj) =>
        new(JsonSerializer.Serialize(obj), Encoding.UTF8, "application/json");

    private static StringContent CreateRawJson(string rawJson) =>
        new(rawJson, Encoding.UTF8, "application/json");

    private static async Task SeedSyllabusesAsync(AuthFlowTests.AuthHost host)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        if (!await db.SyllabusVersions.AnyAsync(s => s.Id == BioSyllabusId))
        {
            db.SyllabusVersions.Add(new SyllabusVersion
            {
                Id = BioSyllabusId,
                SubjectId = BiologyId,
                VersionName = "Biology 2019 Curriculum",
                EffectiveYear = 2019,
                IsCurrent = true
            });
            await db.SaveChangesAsync();
        }
    }

    private static async Task<string> RegisterTeacherAndLoginAsync(
        HttpClient client,
        AuthFlowTests.AuthHost host,
        string email,
        string password = "Valid!Pass123",
        string nic = "912345678V",
        string headline = "Experienced Bio Teacher")
    {
        var reg = new RegisterTeacherRequest(email, password, "Teacher Tester", nic, headline);
        var regResponse = await client.PostAsJsonAsync("/api/v1/auth/register/teacher", reg);
        Assert.Equal(HttpStatusCode.Accepted, regResponse.StatusCode);

        var verifyResponse = await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!));
        Assert.Equal(HttpStatusCode.NoContent, verifyResponse.StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync(p =>
                db.Users.Any(u => u.Id == p.UserId && u.Email == email));
            profile.VerificationStatus = VerificationStatus.Approved;
            profile.VerifiedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        var token = await AuthFlowTests.Login(client, email, password);
        return token.AccessToken;
    }

    private static async Task<(ClassOfferingResponse ClassOffering, ClassBatchResponse Batch)> CreateClassAndBatchAsync(
        HttpClient client,
        string token,
        string className = "Biology Theory",
        string batchName = "Morning Batch 1",
        int capacity = 15,
        DayOfWeek day = DayOfWeek.Monday,
        TimeOnly? startTime = null,
        TimeOnly? endTime = null,
        string tz = "Asia/Colombo")
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var classReq = new CreateClassOfferingRequest(
            Title: className,
            Description: "Class offering description",
            Grade: 12,
            Medium: "Tamil",
            SubjectIds: [BiologyId]
        );
        var classResp = await client.PostAsync("/api/v1/teacher/classes", CreateJson(classReq));
        Assert.Equal(HttpStatusCode.Created, classResp.StatusCode);
        var classOffering = (await classResp.Content.ReadFromJsonAsync<ClassOfferingResponse>())!;

        var startsOn = new DateOnly(2026, 6, 1);
        var endsOn = new DateOnly(2026, 12, 1);
        var batchReq = new CreateClassBatchRequest(
            BatchName: batchName,
            Capacity: capacity,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: day,
                    StartTime: startTime ?? new TimeOnly(8, 30),
                    EndTime: endTime ?? new TimeOnly(10, 30),
                    TimeZoneId: tz,
                    EffectiveFrom: startsOn,
                    EffectiveTo: endsOn
                )
            ]
        );
        var batchResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(batchReq));
        Assert.Equal(HttpStatusCode.Created, batchResp.StatusCode);
        var batch = (await batchResp.Content.ReadFromJsonAsync<ClassBatchResponse>())!;

        return (classOffering, batch);
    }

    [Fact]
    public async Task Successful_partial_edit_preserves_omitted_fields()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "batch-edit@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Edit ONLY batchName
        var patchJson = """
        {
            "batchName": "Updated Morning Theory Batch"
        }
        """;

        var response = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson(patchJson));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Verify headers
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-cache", response.Headers.Pragma.Select(p => p.Name));

        var updated = await response.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.NotNull(updated);
        Assert.Equal("Updated Morning Theory Batch", updated.BatchName);
        Assert.Equal(batch.Capacity, updated.Capacity);
        Assert.Equal(batch.StartsOn, updated.StartsOn);
        Assert.Equal(batch.EndsOn, updated.EndsOn);
        Assert.Equal(batch.Status, updated.Status);
        Assert.Single(updated.Schedules);
        Assert.Equal(batch.Schedules[0].DayOfWeek, updated.Schedules[0].DayOfWeek);
        Assert.NotNull(updated.UpdatedAtUtc);
    }

    [Fact]
    public async Task Successful_capacity_update_and_boundary_checks()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "cap-update@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(client, token, capacity: 10);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Capacity = 20 (Boundary: Accepted)
        var resp20 = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"capacity\": 20}"));
        Assert.Equal(HttpStatusCode.OK, resp20.StatusCode);
        var batch20 = await resp20.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.Equal(20, batch20!.Capacity);

        // 2. Capacity = 1 (Boundary: Accepted)
        var resp1 = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"capacity\": 1}"));
        Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
        var batch1 = await resp1.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.Equal(1, batch1!.Capacity);

        // 3. Capacity = 0 (Rejected)
        var resp0 = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"capacity\": 0}"));
        Assert.Equal(HttpStatusCode.BadRequest, resp0.StatusCode);

        // 4. Capacity = 21 (Rejected)
        var resp21 = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"capacity\": 21}"));
        Assert.Equal(HttpStatusCode.BadRequest, resp21.StatusCode);
    }

    [Fact]
    public async Task Capacity_reduction_below_occupied_seats_returns_409()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "occupied-seats@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(client, token, capacity: 10);

        // Seed 3 active enrollments and 1 unexpired pending reservation in DB
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var s1 = Guid.NewGuid();
            var s2 = Guid.NewGuid();
            var s3 = Guid.NewGuid();
            var s4 = Guid.NewGuid();

            db.Enrollments.AddRange(
                new Enrollment { Id = Guid.NewGuid(), BatchId = batch.Id, StudentId = s1, Status = EnrollmentStatus.Active, AccessStartsAtUtc = DateTimeOffset.UtcNow },
                new Enrollment { Id = Guid.NewGuid(), BatchId = batch.Id, StudentId = s2, Status = EnrollmentStatus.Active, AccessStartsAtUtc = DateTimeOffset.UtcNow },
                new Enrollment { Id = Guid.NewGuid(), BatchId = batch.Id, StudentId = s3, Status = EnrollmentStatus.Active, AccessStartsAtUtc = DateTimeOffset.UtcNow }
            );

            db.BatchSeatReservations.Add(
                new BatchSeatReservation { Id = Guid.NewGuid(), BatchId = batch.Id, StudentId = s4, Status = SeatReservationStatus.Pending, ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(15) }
            );

            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Attempt to reduce capacity to 3 when 4 seats are occupied (3 active enrollments + 1 pending reservation)
        var conflictResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"capacity\": 3}"));
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);

        // Reducing to exactly 4 (matching occupied) succeeds
        var okResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"capacity\": 4}"));
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
        var updatedBatch = await okResp.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.Equal(4, updatedBatch!.Capacity);
    }

    [Fact]
    public async Task Successful_schedule_replacement()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "sched-replace@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(client, token, day: DayOfWeek.Monday);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Replace schedule with Friday schedule
        var replaceJson = """
        {
            "schedules": [
                {
                    "dayOfWeek": "Friday",
                    "startTime": "15:00:00",
                    "endTime": "17:00:00",
                    "timeZoneId": "Asia/Colombo"
                }
            ]
        }
        """;

        var response = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson(replaceJson));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await response.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.NotNull(updated);
        Assert.Single(updated.Schedules);
        Assert.Equal("Friday", updated.Schedules[0].DayOfWeek);
        Assert.Equal(new TimeOnly(15, 0), updated.Schedules[0].StartTime);
        Assert.Equal(new TimeOnly(17, 0), updated.Schedules[0].EndTime);

        // Check DB that only 1 schedule exists now
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var count = await db.BatchSchedules.CountAsync(s => s.BatchId == batch.Id);
        Assert.Equal(1, count);
        var savedSched = await db.BatchSchedules.SingleAsync(s => s.BatchId == batch.Id);
        Assert.Equal(DayOfWeek.Friday, savedSched.DayOfWeek);
    }

    [Fact]
    public async Task Ownership_and_role_isolation()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacher1Token = await RegisterTeacherAndLoginAsync(client, host, "teacher1-batch@example.test", nic: "912345671V");
        var (_, batch1) = await CreateClassAndBatchAsync(client, teacher1Token, "Class T1", "Batch T1");

        // 1. Anonymous caller returns 401
        client.DefaultRequestHeaders.Authorization = null;
        var anonResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch1.Id}", CreateRawJson("{\"batchName\": \"Hacked\"}"));
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        // 2. Student caller returns 403
        await AuthFlowTests.RegisterAndVerify(client, host, "student-patch@example.test");
        var studentToken = await AuthFlowTests.Login(client, "student-patch@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);

        var studentResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch1.Id}", CreateRawJson("{\"batchName\": \"Student Edit\"}"));
        Assert.Equal(HttpStatusCode.Forbidden, studentResp.StatusCode);

        // 3. Other teacher returns 404 (isolation without leaking existence)
        var teacher2Token = await RegisterTeacherAndLoginAsync(client, host, "teacher2-batch@example.test", nic: "912345672V");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacher2Token);

        var crossResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch1.Id}", CreateRawJson("{\"batchName\": \"T2 Tampering\"}"));
        Assert.Equal(HttpStatusCode.NotFound, crossResp.StatusCode);

        // 4. Nonexistent batch returns 404
        var nonExistentResp = await client.PatchAsync($"/api/v1/teacher/batches/{Guid.NewGuid()}", CreateRawJson("{\"batchName\": \"Ghost\"}"));
        Assert.Equal(HttpStatusCode.NotFound, nonExistentResp.StatusCode);
    }

    [Fact]
    public async Task Invalid_null_empty_and_unknown_input()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "invalid-input@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Empty body {}
        var emptyResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{}"));
        Assert.Equal(HttpStatusCode.BadRequest, emptyResp.StatusCode);

        // 2. Explicit null for batchName
        var nullNameResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"batchName\": null}"));
        Assert.Equal(HttpStatusCode.BadRequest, nullNameResp.StatusCode);

        // 3. Explicit null for capacity
        var nullCapResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"capacity\": null}"));
        Assert.Equal(HttpStatusCode.BadRequest, nullCapResp.StatusCode);

        // 4. Unknown property price
        var priceResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"price\": 5000}"));
        Assert.Equal(HttpStatusCode.BadRequest, priceResp.StatusCode);

        // 5. Read-only property id
        var idResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson($"{{\"id\": \"{Guid.NewGuid()}\"}}"));
        Assert.Equal(HttpStatusCode.BadRequest, idResp.StatusCode);

        // 6. Malformed JSON
        var malformedResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{ invalid json "));
        Assert.Equal(HttpStatusCode.BadRequest, malformedResp.StatusCode);
    }

    [Fact]
    public async Task Timezone_aware_conflicts_and_self_exclusion()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "tz-conflicts@example.test");

        // Batch 1: Monday 14:00 - 16:00 Asia/Colombo
        var (_, batch1) = await CreateClassAndBatchAsync(client, token, "Class 1", "Batch 1", day: DayOfWeek.Monday,
            startTime: new TimeOnly(14, 0), endTime: new TimeOnly(16, 0), tz: "Asia/Colombo");

        // Batch 2: Tuesday 09:00 - 11:00 Asia/Colombo
        var (_, batch2) = await CreateClassAndBatchAsync(client, token, "Class 2", "Batch 2", day: DayOfWeek.Tuesday,
            startTime: new TimeOnly(9, 0), endTime: new TimeOnly(11, 0), tz: "Asia/Colombo");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Self-exclusion: Updating Batch 1 with its own existing schedule does NOT conflict with itself
        var selfUpdateJson = """
        {
            "schedules": [
                {
                    "dayOfWeek": "Monday",
                    "startTime": "14:00:00",
                    "endTime": "16:00:00",
                    "timeZoneId": "Asia/Colombo"
                }
            ]
        }
        """;
        var selfResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch1.Id}", CreateRawJson(selfUpdateJson));
        Assert.Equal(HttpStatusCode.OK, selfResp.StatusCode);

        // 2. Conflict with Batch 2: Attempting to move Batch 1 to Tuesday 09:30 - 11:30 (overlaps Batch 2)
        var conflictJson = """
        {
            "schedules": [
                {
                    "dayOfWeek": "Tuesday",
                    "startTime": "09:30:00",
                    "endTime": "11:30:00",
                    "timeZoneId": "Asia/Colombo"
                }
            ]
        }
        """;
        var conflictResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch1.Id}", CreateRawJson(conflictJson));
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);
    }

    [Fact]
    public async Task Lifecycle_and_cancellation_rules()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "lifecycle-batch@example.test");
        var (classOffering, batch) = await CreateClassAndBatchAsync(client, token);

        // Seed a pending reservation for this batch
        var reservationId = Guid.NewGuid();
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            db.BatchSeatReservations.Add(new BatchSeatReservation
            {
                Id = reservationId,
                BatchId = batch.Id,
                StudentId = Guid.NewGuid(),
                Status = SeatReservationStatus.Pending,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30)
            });
            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Cancel the batch
        var cancelResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"status\": \"Cancelled\"}"));
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
        var cancelledBatch = await cancelResp.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.Equal("Cancelled", cancelledBatch!.Status);
        var cancelledUpdatedAt = cancelledBatch.UpdatedAtUtc;

        // Verify in DB that pending reservation is cancelled and batch status is Cancelled
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var savedBatch = await db.ClassBatches.FirstAsync(b => b.Id == batch.Id);
            Assert.Equal(BatchStatus.Cancelled, savedBatch.Status);

            var savedRes = await db.BatchSeatReservations.FirstAsync(r => r.Id == reservationId);
            Assert.Equal(SeatReservationStatus.Cancelled, savedRes.Status);
        }

        // 2. Cancellation retry regression: Identical cancellation retry returns 200 OK without repeating side effects
        var retryCancelResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"status\": \"Cancelled\"}"));
        Assert.Equal(HttpStatusCode.OK, retryCancelResp.StatusCode);
        var retriedBatch = await retryCancelResp.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.Equal("Cancelled", retriedBatch!.Status);
        Assert.Equal(cancelledUpdatedAt, retriedBatch.UpdatedAtUtc);

        // 3. Attempting to edit an already Cancelled batch (e.g. rename or un-cancel) returns 409 Conflict
        var editCancelledResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"batchName\": \"Revive\"}"));
        Assert.Equal(HttpStatusCode.Conflict, editCancelledResp.StatusCode);

        var unCancelResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"status\": \"Draft\"}"));
        Assert.Equal(HttpStatusCode.Conflict, unCancelResp.StatusCode);

        // 3. Attempting to edit a batch of an Archived class returns 409 Conflict
        var (_, batch2) = await CreateClassAndBatchAsync(client, token, "Class To Archive", "Batch 2");
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var cl = await db.ClassOfferings.FirstAsync(c => c.Id == batch2.ClassOfferingId);
            cl.Status = ClassStatus.Archived;
            await db.SaveChangesAsync();
        }

        var archiveResp = await client.PatchAsync($"/api/v1/teacher/batches/{batch2.Id}", CreateRawJson("{\"batchName\": \"Archived Edit\"}"));
        Assert.Equal(HttpStatusCode.Conflict, archiveResp.StatusCode);
    }

    [Fact]
    public async Task Rescheduling_protection_when_active_enrollments_exist()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "resched-batch@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(client, token);

        // Seed active enrollment
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            db.Enrollments.Add(new Enrollment
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                StudentId = Guid.NewGuid(),
                Status = EnrollmentStatus.Active,
                AccessStartsAtUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Attempting to change schedules on a batch with active enrollments returns 409 Conflict (must use /reschedule)
        var changeSchedJson = """
        {
            "schedules": [
                {
                    "dayOfWeek": "Sunday",
                    "startTime": "10:00:00",
                    "endTime": "12:00:00",
                    "timeZoneId": "Asia/Colombo"
                }
            ]
        }
        """;
        var reschedConflict = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson(changeSchedJson));
        Assert.Equal(HttpStatusCode.Conflict, reschedConflict.StatusCode);

        // But non-scheduling changes (e.g. batchName) still succeed
        var nameOk = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson("{\"batchName\": \"Renamed Batch With Students\"}"));
        Assert.Equal(HttpStatusCode.OK, nameOk.StatusCode);
    }

    [Fact]
    public async Task Idempotency_and_timestamps()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "idempotent-batch@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Initial edit
        var editJson = "{\"batchName\": \"First Edit\"}";
        var resp1 = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson(editJson));
        Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
        var res1 = await resp1.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.NotNull(res1!.UpdatedAtUtc);
        var initialUpdated = res1.UpdatedAtUtc;

        // 2. Identical retry: returns 200 OK without updating UpdatedAtUtc
        var resp2 = await client.PatchAsync($"/api/v1/teacher/batches/{batch.Id}", CreateRawJson(editJson));
        Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
        var res2 = await resp2.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.Equal(initialUpdated, res2!.UpdatedAtUtc);
    }
}
