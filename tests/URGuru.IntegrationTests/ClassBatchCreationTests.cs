using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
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

public sealed class ClassBatchCreationTests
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

    private static async Task<ClassOfferingResponse> CreateDraftClassAsync(
        HttpClient client,
        string token,
        string title = "Biology 2026 Batch Offering")
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var req = new CreateClassOfferingRequest(
            Title: title,
            Description: "Class offering for biology students in Grade 12.",
            Grade: 12,
            Medium: "Tamil",
            SubjectIds: [BiologyId]
        );
        var resp = await client.PostAsync("/api/v1/teacher/classes", CreateJson(req));
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<ClassOfferingResponse>())!;
    }

    [Fact]
    public async Task Successful_batch_and_schedule_persistence()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "batch-create@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var startsOn = new DateOnly(2026, 6, 1);
        var endsOn = new DateOnly(2026, 12, 1);

        var payload = new CreateClassBatchRequest(
            BatchName: "Morning Theory Batch A",
            Capacity: 15,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(8, 30),
                    EndTime: new TimeOnly(10, 30),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: startsOn,
                    EffectiveTo: endsOn
                ),
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Thursday,
                    StartTime: new TimeOnly(14, 0),
                    EndTime: new TimeOnly(16, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: startsOn,
                    EffectiveTo: endsOn
                )
            ]
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // Verify headers
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-cache", response.Headers.Pragma.Select(p => p.Name));

        var batch = await response.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.NotNull(batch);
        Assert.NotEqual(Guid.Empty, batch.Id);
        Assert.Equal(classOffering.Id, batch.ClassOfferingId);
        Assert.Equal("Morning Theory Batch A", batch.BatchName);
        Assert.Equal(15, batch.Capacity);
        Assert.Equal("Draft", batch.Status);
        Assert.Equal(startsOn, batch.StartsOn);
        Assert.Equal(endsOn, batch.EndsOn);
        Assert.Null(batch.UpdatedAtUtc);
        Assert.Equal(2, batch.Schedules.Count);

        var mondaySchedule = batch.Schedules.First(s => s.DayOfWeek == "Monday");
        Assert.Equal(new TimeOnly(8, 30), mondaySchedule.StartTime);
        Assert.Equal(new TimeOnly(10, 30), mondaySchedule.EndTime);
        Assert.Equal("Asia/Colombo", mondaySchedule.TimeZoneId);

        // Verify database persistence
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var savedBatch = await db.ClassBatches
            .Include(b => b.BatchSchedules)
            .FirstOrDefaultAsync(b => b.Id == batch.Id);

        Assert.NotNull(savedBatch);
        Assert.Equal("Morning Theory Batch A", savedBatch.BatchName);
        Assert.Equal(15, savedBatch.Capacity);
        Assert.Equal(BatchStatus.Draft, savedBatch.Status);
        Assert.Equal(2, savedBatch.BatchSchedules.Count);
    }

    [Fact]
    public async Task Default_capacity_is_20_and_default_timezone_is_Asia_Colombo()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "batch-defaults@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var startsOn = new DateOnly(2026, 7, 1);
        var endsOn = new DateOnly(2026, 11, 30);

        var payload = new CreateClassBatchRequest(
            BatchName: "Default Capacity Batch",
            Capacity: null, // Should default to 20
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Saturday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(11, 0),
                    TimeZoneId: null, // Should default to Asia/Colombo
                    EffectiveFrom: null, // Should default to startsOn
                    EffectiveTo: null // Should default to endsOn
                )
            ]
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var batch = await response.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.NotNull(batch);
        Assert.Equal(20, batch.Capacity);
        Assert.Single(batch.Schedules);
        Assert.Equal("Asia/Colombo", batch.Schedules[0].TimeZoneId);
        Assert.Equal(startsOn, batch.Schedules[0].EffectiveFrom);
        Assert.Equal(endsOn, batch.Schedules[0].EffectiveTo);
    }

    [Fact]
    public async Task Anonymous_request_returns_401()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var payload = new CreateClassBatchRequest(
            BatchName: "Anon Batch",
            Capacity: 20,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{Guid.NewGuid()}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Non_teacher_access_returns_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        // Student caller
        await AuthFlowTests.RegisterAndVerify(client, host, "student-batch@example.test");
        var studentToken = await AuthFlowTests.Login(client, "student-batch@example.test", "Valid!Pass123");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);

        var payload = new CreateClassBatchRequest(
            BatchName: "Student Batch",
            Capacity: 10,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{Guid.NewGuid()}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Missing_teacher_profile_revokes_approved_access()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacherToken = await RegisterTeacherAndLoginAsync(client, host, "missingprofile-batch@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        // Delete teacher profile record
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var profile = await db.TeacherProfiles.SingleAsync();
            db.TeacherProfiles.Remove(profile);
            await db.SaveChangesAsync();
        }

        var payload = new CreateClassBatchRequest(
            BatchName: "Orphan Batch",
            Capacity: 20,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{Guid.NewGuid()}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Missing_or_nonexistent_class_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "teacher-missing-class@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CreateClassBatchRequest(
            BatchName: "Missing Class Batch",
            Capacity: 20,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{Guid.NewGuid()}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Cross_teacher_isolation_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var teacher1Token = await RegisterTeacherAndLoginAsync(client, host, "owner-teacher@example.test", nic: "912345671V");
        var teacher1Class = await CreateDraftClassAsync(client, teacher1Token, "Teacher 1 Exclusive Class");

        var teacher2Token = await RegisterTeacherAndLoginAsync(client, host, "other-teacher@example.test", nic: "912345672V");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacher2Token);

        var payload = new CreateClassBatchRequest(
            BatchName: "Intruder Batch",
            Capacity: 15,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        );

        // Teacher 2 attempts to create batch for Teacher 1's class
        var response = await client.PostAsync($"/api/v1/teacher/classes/{teacher1Class.Id}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Capacity_boundaries_accepted_and_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "capacity-test@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var startsOn = new DateOnly(2026, 6, 1);
        var endsOn = new DateOnly(2026, 12, 1);
        var validSchedule = new CreateBatchScheduleRequest(
            DayOfWeek: DayOfWeek.Tuesday,
            StartTime: new TimeOnly(9, 0),
            EndTime: new TimeOnly(10, 0),
            TimeZoneId: "Asia/Colombo",
            EffectiveFrom: null,
            EffectiveTo: null
        );

        // 1. Capacity = 1 (Boundary: Accepted)
        var resp1 = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "Min Capacity Batch",
            Capacity: 1,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules: [validSchedule]
        )));
        Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);

        // 2. Capacity = 20 (Boundary: Accepted)
        var resp20 = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "Max Capacity Batch",
            Capacity: 20,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules: [validSchedule with { DayOfWeek = DayOfWeek.Wednesday }]
        )));
        Assert.Equal(HttpStatusCode.Created, resp20.StatusCode);

        // 3. Capacity = 0 (Rejected)
        var resp0 = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "Zero Capacity Batch",
            Capacity: 0,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules: [validSchedule]
        )));
        Assert.Equal(HttpStatusCode.BadRequest, resp0.StatusCode);

        // 4. Capacity = 21 (Rejected)
        var resp21 = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "Over Capacity Batch",
            Capacity: 21,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules: [validSchedule]
        )));
        Assert.Equal(HttpStatusCode.BadRequest, resp21.StatusCode);

        // 5. Capacity = -5 (Rejected)
        var respNeg = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "Negative Capacity Batch",
            Capacity: -5,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules: [validSchedule]
        )));
        Assert.Equal(HttpStatusCode.BadRequest, respNeg.StatusCode);
    }

    [Fact]
    public async Task Empty_whitespace_and_excessive_batch_name_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "batch-names@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var startsOn = new DateOnly(2026, 6, 1);
        var endsOn = new DateOnly(2026, 12, 1);
        var validSchedule = new CreateBatchScheduleRequest(
            DayOfWeek: DayOfWeek.Friday,
            StartTime: new TimeOnly(9, 0),
            EndTime: new TimeOnly(10, 0),
            TimeZoneId: "Asia/Colombo",
            EffectiveFrom: null,
            EffectiveTo: null
        );

        // 1. Null / empty
        var emptyResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "",
            Capacity: 10,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules: [validSchedule]
        )));
        Assert.Equal(HttpStatusCode.BadRequest, emptyResp.StatusCode);

        // 2. Whitespace only
        var wsResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "    ",
            Capacity: 10,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules: [validSchedule]
        )));
        Assert.Equal(HttpStatusCode.BadRequest, wsResp.StatusCode);

        // 3. Exceeds 100 characters
        var longResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: new string('A', 101),
            Capacity: 10,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules: [validSchedule]
        )));
        Assert.Equal(HttpStatusCode.BadRequest, longResp.StatusCode);
    }

    [Fact]
    public async Task Invalid_dates_and_times_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "dates-times@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. StartsOn > EndsOn
        var invertedDatesResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "Inverted Dates Batch",
            Capacity: 10,
            StartsOn: new DateOnly(2026, 12, 1),
            EndsOn: new DateOnly(2026, 6, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        )));
        Assert.Equal(HttpStatusCode.BadRequest, invertedDatesResp.StatusCode);

        // 2. StartTime >= EndTime
        var invertedTimeResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "Inverted Time Batch",
            Capacity: 10,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(11, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        )));
        Assert.Equal(HttpStatusCode.BadRequest, invertedTimeResp.StatusCode);

        // 3. Schedule EffectiveTo < EffectiveFrom
        var invertedEffResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "Inverted Effective Batch",
            Capacity: 10,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: new DateOnly(2026, 10, 1),
                    EffectiveTo: new DateOnly(2026, 8, 1)
                )
            ]
        )));
        Assert.Equal(HttpStatusCode.BadRequest, invertedEffResp.StatusCode);

        // 4. EffectiveFrom outside batch date range
        var outOfRangeResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(new CreateClassBatchRequest(
            BatchName: "Out of Range Batch",
            Capacity: 10,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: new DateOnly(2026, 5, 1), // earlier than startsOn
                    EffectiveTo: new DateOnly(2026, 12, 1)
                )
            ]
        )));
        Assert.Equal(HttpStatusCode.BadRequest, outOfRangeResp.StatusCode);
    }

    [Fact]
    public async Task Invalid_timezone_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "tz-test@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CreateClassBatchRequest(
            BatchName: "Bad Timezone Batch",
            Capacity: 10,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Invalid/FakeTimeZone_123",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task No_schedules_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "no-schedules@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CreateClassBatchRequest(
            BatchName: "Empty Schedules Batch",
            Capacity: 10,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules: []
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Overlapping_schedules_within_same_batch_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "overlapping-batch@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var startsOn = new DateOnly(2026, 6, 1);
        var endsOn = new DateOnly(2026, 12, 1);

        // Schedule 1: Monday 09:00 - 11:00
        // Schedule 2: Monday 10:30 - 12:30 (overlaps by 30 mins)
        var payload = new CreateClassBatchRequest(
            BatchName: "Internal Overlap Batch",
            Capacity: 10,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(11, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: startsOn,
                    EffectiveTo: endsOn
                ),
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(10, 30),
                    EndTime: new TimeOnly(12, 30),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: startsOn,
                    EffectiveTo: endsOn
                )
            ]
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Teacher_scheduling_conflict_across_existing_batches_returns_409()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "conflict-teacher@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var startsOn = new DateOnly(2026, 6, 1);
        var endsOn = new DateOnly(2026, 12, 1);

        // 1. Create first batch successfully: Wednesday 14:00 - 16:00
        var batch1Payload = new CreateClassBatchRequest(
            BatchName: "Batch 1 Wednesday",
            Capacity: 15,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Wednesday,
                    StartTime: new TimeOnly(14, 0),
                    EndTime: new TimeOnly(16, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: startsOn,
                    EffectiveTo: endsOn
                )
            ]
        );
        var resp1 = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(batch1Payload));
        Assert.Equal(HttpStatusCode.Created, resp1.StatusCode);

        // 2. Attempt to create second batch with conflicting schedule: Wednesday 15:00 - 17:00
        var batch2Conflicting = new CreateClassBatchRequest(
            BatchName: "Batch 2 Conflicting Wednesday",
            Capacity: 15,
            StartsOn: startsOn,
            EndsOn: endsOn,
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Wednesday,
                    StartTime: new TimeOnly(15, 0),
                    EndTime: new TimeOnly(17, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: startsOn,
                    EffectiveTo: endsOn
                )
            ]
        );
        var resp2 = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(batch2Conflicting));
        Assert.Equal(HttpStatusCode.Conflict, resp2.StatusCode);
    }

    [Fact]
    public async Task Archived_class_cannot_accept_batches_returns_409()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "archived-class@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);

        // Mark class as Archived in DB
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var offering = await db.ClassOfferings.FirstAsync(c => c.Id == classOffering.Id);
            offering.Status = ClassStatus.Archived;
            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CreateClassBatchRequest(
            BatchName: "Archived Batch Attempt",
            Capacity: 10,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Published_class_accepts_batch_creation()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "published-class@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);

        // Mark class as Published in DB
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var offering = await db.ClassOfferings.FirstAsync(c => c.Id == classOffering.Id);
            offering.Status = ClassStatus.Published;
            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CreateClassBatchRequest(
            BatchName: "Published Class Batch",
            Capacity: 12,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Saturday,
                    StartTime: new TimeOnly(10, 0),
                    EndTime: new TimeOnly(12, 0),
                    TimeZoneId: "Asia/Colombo",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        );

        var response = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var batch = await response.Content.ReadFromJsonAsync<ClassBatchResponse>();
        Assert.NotNull(batch);
        Assert.Equal(12, batch.Capacity);
        Assert.Equal("Draft", batch.Status);
    }

    [Fact]
    public async Task Forbidden_fields_and_invalid_json_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "forbidden-batch@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Attempting to pass price
        var priceJson = $$"""
        {
            "batchName": "Price Batch",
            "capacity": 10,
            "startsOn": "2026-06-01",
            "endsOn": "2026-12-01",
            "price": 5000.00,
            "schedules": [
                {
                    "dayOfWeek": "Monday",
                    "startTime": "09:00:00",
                    "endTime": "10:00:00",
                    "timeZoneId": "Asia/Colombo"
                }
            ]
        }
        """;
        var priceResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateRawJson(priceJson));
        Assert.Equal(HttpStatusCode.BadRequest, priceResp.StatusCode);

        // 2. Attempting to pass status
        var statusJson = $$"""
        {
            "batchName": "Status Batch",
            "capacity": 10,
            "startsOn": "2026-06-01",
            "endsOn": "2026-12-01",
            "status": "Ongoing",
            "schedules": [
                {
                    "dayOfWeek": "Monday",
                    "startTime": "09:00:00",
                    "endTime": "10:00:00",
                    "timeZoneId": "Asia/Colombo"
                }
            ]
        }
        """;
        var statusResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateRawJson(statusJson));
        Assert.Equal(HttpStatusCode.BadRequest, statusResp.StatusCode);

        // 3. Attempting to pass id
        var idJson = $$"""
        {
            "id": "{{Guid.NewGuid()}}",
            "batchName": "Id Batch",
            "capacity": 10,
            "startsOn": "2026-06-01",
            "endsOn": "2026-12-01",
            "schedules": [
                {
                    "dayOfWeek": "Monday",
                    "startTime": "09:00:00",
                    "endTime": "10:00:00",
                    "timeZoneId": "Asia/Colombo"
                }
            ]
        }
        """;
        var idResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateRawJson(idJson));
        Assert.Equal(HttpStatusCode.BadRequest, idResp.StatusCode);

        // 4. Invalid JSON syntax
        var malformedJson = "{ batchName: \"broken\", capacity: }";
        var malformedResp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateRawJson(malformedJson));
        Assert.Equal(HttpStatusCode.BadRequest, malformedResp.StatusCode);
    }

    [Fact]
    public async Task Failed_requests_leave_no_partial_batch_or_schedule_records()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedSyllabusesAsync(host);

        var token = await RegisterTeacherAndLoginAsync(client, host, "partial-check@example.test");
        var classOffering = await CreateDraftClassAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Attempt creation with invalid timezone -> will fail validation
        var payload = new CreateClassBatchRequest(
            BatchName: "Fail Batch Rollback Test",
            Capacity: 10,
            StartsOn: new DateOnly(2026, 6, 1),
            EndsOn: new DateOnly(2026, 12, 1),
            Schedules:
            [
                new CreateBatchScheduleRequest(
                    DayOfWeek: DayOfWeek.Monday,
                    StartTime: new TimeOnly(9, 0),
                    EndTime: new TimeOnly(10, 0),
                    TimeZoneId: "NonExistent/Invalid_Timezone",
                    EffectiveFrom: null,
                    EffectiveTo: null
                )
            ]
        );

        var resp = await client.PostAsync($"/api/v1/teacher/classes/{classOffering.Id}/batches", CreateJson(payload));
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);

        // Verify in DB that no batch or schedules were saved
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var exists = await db.ClassBatches.AnyAsync(b => b.BatchName == "Fail Batch Rollback Test");
        Assert.False(exists);
    }
}
