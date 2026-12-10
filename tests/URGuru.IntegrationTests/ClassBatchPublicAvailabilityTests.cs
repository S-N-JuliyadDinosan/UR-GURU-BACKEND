using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Classes;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Core;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class ClassBatchPublicAvailabilityTests
{
    private static readonly Guid BiologyId = Guid.Parse("88888888-8888-8888-8888-888888888881");

    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task SeedCatalogAsync(AuthFlowTests.AuthHost host)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        if (!await db.Subjects.AnyAsync(s => s.Id == BiologyId))
        {
            db.Subjects.Add(new Subject
            {
                Id = BiologyId,
                Code = "BIO",
                Name = "Biology",
                IsActive = true
            });
            await db.SaveChangesAsync();
        }
    }

    private static async Task<Guid> CreateApprovedTeacherAsync(
        AuthFlowTests.AuthHost host,
        string email,
        VerificationStatus verificationStatus = VerificationStatus.Approved,
        bool isActive = true,
        DateTimeOffset? suspendedAt = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = "Prof. Silva",
            IsActive = isActive,
            SuspendedAtUtc = suspendedAt
        };
        db.Users.Add(user);

        var profile = new TeacherProfile
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Headline = "Senior Lecturer",
            Bio = "Top Biology teacher",
            NicNumber = "197012345678",
            VerificationStatus = verificationStatus,
            VerifiedAtUtc = verificationStatus == VerificationStatus.Approved ? DateTimeOffset.UtcNow : null
        };
        db.TeacherProfiles.Add(profile);

        await db.SaveChangesAsync();
        return profile.Id;
    }

    private static async Task<ClassOffering> CreateClassAsync(
        AuthFlowTests.AuthHost host,
        Guid teacherProfileId,
        string title,
        ClassStatus status = ClassStatus.Published)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var offering = new ClassOffering
        {
            Id = Guid.NewGuid(),
            TeacherProfileId = teacherProfileId,
            Title = title,
            Description = "Class Description",
            Grade = 12,
            Medium = "Tamil",
            Status = status,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        offering.ClassSubjects.Add(new ClassSubject
        {
            ClassOfferingId = offering.Id,
            SubjectId = BiologyId
        });

        db.ClassOfferings.Add(offering);
        await db.SaveChangesAsync();
        return offering;
    }

    private static async Task<ClassBatch> CreateBatchAsync(
        AuthFlowTests.AuthHost host,
        Guid classOfferingId,
        string batchName,
        int capacity = 20,
        BatchStatus status = BatchStatus.Scheduled,
        DateOnly? startsOn = null,
        DateOnly? endsOn = null,
        DateTimeOffset? createdAt = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var batch = new ClassBatch
        {
            Id = Guid.NewGuid(),
            ClassOfferingId = classOfferingId,
            BatchName = batchName,
            Capacity = capacity,
            Status = status,
            StartsOn = startsOn ?? new DateOnly(2027, 1, 1),
            EndsOn = endsOn ?? new DateOnly(2027, 12, 31),
            CreatedAtUtc = createdAt ?? DateTimeOffset.UtcNow
        };

        batch.BatchSchedules.Add(new BatchSchedule
        {
            Id = Guid.NewGuid(),
            BatchId = batch.Id,
            DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(17, 0),
            EndTime = new TimeOnly(19, 0),
            TimeZoneId = "Asia/Colombo",
            EffectiveFrom = batch.StartsOn,
            EffectiveTo = batch.EndsOn
        });

        db.ClassBatches.Add(batch);
        await db.SaveChangesAsync();
        return batch;
    }

    [Fact]
    public async Task Anonymous_access_succeeds_with_cache_headers()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var tId = await CreateApprovedTeacherAsync(host, "anon-batch-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Public Class");
        await CreateBatchAsync(host, offering.Id, "Batch Alpha", capacity: 20, status: BatchStatus.Scheduled);

        client.DefaultRequestHeaders.Authorization = null;

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}/batches");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Verify cache headers
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-cache", response.Headers.Pragma.Select(p => p.Name));

        var batches = await response.Content.ReadFromJsonAsync<List<PublicClassBatchResponse>>();
        Assert.NotNull(batches);
        Assert.Single(batches);
        Assert.Equal("Batch Alpha", batches[0].BatchName);
        Assert.Equal(20, batches[0].Capacity);
        Assert.Equal(0, batches[0].OccupiedSeats);
        Assert.Equal(0, batches[0].ReservedSeats);
        Assert.Equal(20, batches[0].AvailableSeats);
    }

    [Fact]
    public async Task Hidden_and_nonexistent_classes_return_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        // 1. Nonexistent class
        var res1 = await client.GetAsync($"/api/v1/classes/{Guid.NewGuid()}/batches");
        Assert.Equal(HttpStatusCode.NotFound, res1.StatusCode);

        // 2. Draft and Archived classes
        var tId = await CreateApprovedTeacherAsync(host, "hidden-classes-t@example.test");
        var draftClass = await CreateClassAsync(host, tId, "Draft Class", ClassStatus.Draft);
        var archivedClass = await CreateClassAsync(host, tId, "Archived Class", ClassStatus.Archived);

        var resDraft = await client.GetAsync($"/api/v1/classes/{draftClass.Id}/batches");
        var resArchived = await client.GetAsync($"/api/v1/classes/{archivedClass.Id}/batches");
        Assert.Equal(HttpStatusCode.NotFound, resDraft.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, resArchived.StatusCode);

        // 3. Unapproved teacher class
        var tPending = await CreateApprovedTeacherAsync(host, "pending-t@example.test", verificationStatus: VerificationStatus.Pending);
        var pendingClass = await CreateClassAsync(host, tPending, "Pending Class");
        var resPending = await client.GetAsync($"/api/v1/classes/{pendingClass.Id}/batches");
        Assert.Equal(HttpStatusCode.NotFound, resPending.StatusCode);

        // 4. Inactive teacher user class
        var tInactive = await CreateApprovedTeacherAsync(host, "inactive-t@example.test", isActive: false);
        var inactiveClass = await CreateClassAsync(host, tInactive, "Inactive Class");
        var resInactive = await client.GetAsync($"/api/v1/classes/{inactiveClass.Id}/batches");
        Assert.Equal(HttpStatusCode.NotFound, resInactive.StatusCode);

        // 5. Suspended teacher user class
        var tSuspended = await CreateApprovedTeacherAsync(host, "suspended-t@example.test", suspendedAt: DateTimeOffset.UtcNow);
        var suspendedClass = await CreateClassAsync(host, tSuspended, "Suspended Class");
        var resSuspended = await client.GetAsync($"/api/v1/classes/{suspendedClass.Id}/batches");
        Assert.Equal(HttpStatusCode.NotFound, resSuspended.StatusCode);
    }

    [Fact]
    public async Task Visible_class_with_no_eligible_batches_returns_empty_collection()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var tId = await CreateApprovedTeacherAsync(host, "empty-batches-t@example.test");

        // Case A: Class with 0 batches
        var offeringA = await CreateClassAsync(host, tId, "Class Without Batches");
        var resA = await client.GetAsync($"/api/v1/classes/{offeringA.Id}/batches");
        Assert.Equal(HttpStatusCode.OK, resA.StatusCode);
        var batchesA = await resA.Content.ReadFromJsonAsync<List<PublicClassBatchResponse>>();
        Assert.NotNull(batchesA);
        Assert.Empty(batchesA);

        // Case B: Class with only Draft, Cancelled, and Completed batches
        var offeringB = await CreateClassAsync(host, tId, "Class With Non-Eligible Batches");
        await CreateBatchAsync(host, offeringB.Id, "Draft Batch", status: BatchStatus.Draft);
        await CreateBatchAsync(host, offeringB.Id, "Cancelled Batch", status: BatchStatus.Cancelled);
        await CreateBatchAsync(host, offeringB.Id, "Completed Batch", status: BatchStatus.Completed);

        var resB = await client.GetAsync($"/api/v1/classes/{offeringB.Id}/batches");
        Assert.Equal(HttpStatusCode.OK, resB.StatusCode);
        var batchesB = await resB.Content.ReadFromJsonAsync<List<PublicClassBatchResponse>>();
        Assert.NotNull(batchesB);
        Assert.Empty(batchesB);
    }

    [Fact]
    public async Task Batch_lifecycle_visibility_returns_only_scheduled_and_ongoing()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var tId = await CreateApprovedTeacherAsync(host, "lifecycle-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Lifecycle Class");

        await CreateBatchAsync(host, offering.Id, "Draft Batch", status: BatchStatus.Draft);
        var scheduled = await CreateBatchAsync(host, offering.Id, "Scheduled Batch", status: BatchStatus.Scheduled);
        var ongoing = await CreateBatchAsync(host, offering.Id, "Ongoing Batch", status: BatchStatus.Ongoing);
        await CreateBatchAsync(host, offering.Id, "Completed Batch", status: BatchStatus.Completed);
        await CreateBatchAsync(host, offering.Id, "Cancelled Batch", status: BatchStatus.Cancelled);

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}/batches");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var batches = await response.Content.ReadFromJsonAsync<List<PublicClassBatchResponse>>();
        Assert.NotNull(batches);
        Assert.Equal(2, batches.Count);

        var names = batches.Select(b => b.BatchName).ToHashSet();
        Assert.Contains("Scheduled Batch", names);
        Assert.Contains("Ongoing Batch", names);
        Assert.DoesNotContain("Draft Batch", names);
        Assert.DoesNotContain("Completed Batch", names);
        Assert.DoesNotContain("Cancelled Batch", names);
    }

    [Fact]
    public async Task Occupied_seats_and_unexpired_pending_reservations_reduce_availability()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var tId = await CreateApprovedTeacherAsync(host, "seats-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Seated Class");
        var batch = await CreateBatchAsync(host, offering.Id, "Batch Beta", capacity: 20);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

            // 3 Active enrollments
            for (int i = 0; i < 3; i++)
            {
                db.Enrollments.Add(new Enrollment
                {
                    Id = Guid.NewGuid(),
                    BatchId = batch.Id,
                    StudentId = Guid.NewGuid(),
                    Status = EnrollmentStatus.Active,
                    AccessStartsAtUtc = DateTimeOffset.UtcNow
                });
            }

            // 2 Unexpired Pending reservations (expires in 10 minutes)
            for (int i = 0; i < 2; i++)
            {
                db.BatchSeatReservations.Add(new BatchSeatReservation
                {
                    Id = Guid.NewGuid(),
                    BatchId = batch.Id,
                    StudentId = Guid.NewGuid(),
                    Status = SeatReservationStatus.Pending,
                    ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10)
                });
            }

            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}/batches");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var batches = await response.Content.ReadFromJsonAsync<List<PublicClassBatchResponse>>();
        Assert.NotNull(batches);
        var b = Assert.Single(batches);

        Assert.Equal(20, b.Capacity);
        Assert.Equal(3, b.OccupiedSeats);
        Assert.Equal(2, b.ReservedSeats);
        Assert.Equal(15, b.AvailableSeats); // 20 - 3 - 2 = 15
    }

    [Fact]
    public async Task Expired_and_cancelled_reservations_do_not_consume_seats()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var tId = await CreateApprovedTeacherAsync(host, "expired-seats-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Expiry Class");
        var batch = await CreateBatchAsync(host, offering.Id, "Batch Gamma", capacity: 20);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

            // 1 Expired pending reservation (expired 10 minutes ago)
            db.BatchSeatReservations.Add(new BatchSeatReservation
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                StudentId = Guid.NewGuid(),
                Status = SeatReservationStatus.Pending,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-10)
            });

            // 1 Cancelled reservation
            db.BatchSeatReservations.Add(new BatchSeatReservation
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                StudentId = Guid.NewGuid(),
                Status = SeatReservationStatus.Cancelled,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10)
            });

            // 1 Cancelled enrollment
            db.Enrollments.Add(new Enrollment
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                StudentId = Guid.NewGuid(),
                Status = EnrollmentStatus.Cancelled,
                AccessStartsAtUtc = DateTimeOffset.UtcNow
            });

            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}/batches");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var batches = await response.Content.ReadFromJsonAsync<List<PublicClassBatchResponse>>();
        Assert.NotNull(batches);
        var b = Assert.Single(batches);

        Assert.Equal(20, b.Capacity);
        Assert.Equal(0, b.OccupiedSeats);
        Assert.Equal(0, b.ReservedSeats);
        Assert.Equal(20, b.AvailableSeats);
    }

    [Fact]
    public async Task Confirmed_reservations_are_not_double_counted_with_active_enrollments()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var tId = await CreateApprovedTeacherAsync(host, "double-count-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Deduplication Class");
        var batch = await CreateBatchAsync(host, offering.Id, "Batch Delta", capacity: 10);

        var studentA = Guid.NewGuid();
        var studentB = Guid.NewGuid();
        var orderA = Guid.NewGuid();

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

            // Student A: Has a Confirmed reservation AND an active enrollment (should count ONCE as Occupied)
            db.BatchSeatReservations.Add(new BatchSeatReservation
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                StudentId = studentA,
                OrderId = orderA,
                Status = SeatReservationStatus.Confirmed,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(1)
            });

            db.Enrollments.Add(new Enrollment
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                StudentId = studentA,
                OrderId = orderA,
                Status = EnrollmentStatus.Active,
                AccessStartsAtUtc = DateTimeOffset.UtcNow
            });

            // Student B: Has a Confirmed reservation, NOT enrolled yet (should count ONCE as Reserved)
            db.BatchSeatReservations.Add(new BatchSeatReservation
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                StudentId = studentB,
                Status = SeatReservationStatus.Confirmed,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(1)
            });

            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}/batches");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var batches = await response.Content.ReadFromJsonAsync<List<PublicClassBatchResponse>>();
        Assert.NotNull(batches);
        var b = Assert.Single(batches);

        Assert.Equal(10, b.Capacity);
        Assert.Equal(1, b.OccupiedSeats); // Student A
        Assert.Equal(1, b.ReservedSeats); // Student B
        Assert.Equal(8, b.AvailableSeats); // 10 - 1 - 1 = 8
    }

    [Fact]
    public async Task Overcapacity_case_never_exposes_negative_availability()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var tId = await CreateApprovedTeacherAsync(host, "overcapacity-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Full/Overcapacity Class");
        var batch = await CreateBatchAsync(host, offering.Id, "Batch Epsilon", capacity: 5);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

            // 7 active enrollments on a capacity of 5
            for (int i = 0; i < 7; i++)
            {
                db.Enrollments.Add(new Enrollment
                {
                    Id = Guid.NewGuid(),
                    BatchId = batch.Id,
                    StudentId = Guid.NewGuid(),
                    Status = EnrollmentStatus.Active,
                    AccessStartsAtUtc = DateTimeOffset.UtcNow
                });
            }

            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}/batches");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var batches = await response.Content.ReadFromJsonAsync<List<PublicClassBatchResponse>>();
        Assert.NotNull(batches);
        var b = Assert.Single(batches);

        Assert.Equal(5, b.Capacity);
        Assert.Equal(7, b.OccupiedSeats);
        Assert.Equal(0, b.ReservedSeats);
        Assert.Equal(0, b.AvailableSeats); // Clamped at 0, never negative!
    }

    [Fact]
    public async Task Stable_ordering_schedule_fields_and_privacy_safeguards()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var tId = await CreateApprovedTeacherAsync(host, "privacy-order-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Ordering Class");

        var studentId = Guid.NewGuid();
        var orderId = Guid.NewGuid();

        // Batch 2: Starts earlier
        var b2 = await CreateBatchAsync(host, offering.Id, "Earlier Batch", capacity: 15,
            startsOn: new DateOnly(2027, 2, 1),
            createdAt: DateTimeOffset.UtcNow.AddMinutes(5));

        // Batch 1: Starts later
        var b1 = await CreateBatchAsync(host, offering.Id, "Later Batch", capacity: 20,
            startsOn: new DateOnly(2027, 5, 1),
            createdAt: DateTimeOffset.UtcNow);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            db.Enrollments.Add(new Enrollment
            {
                Id = Guid.NewGuid(),
                BatchId = b2.Id,
                StudentId = studentId,
                OrderId = orderId,
                Status = EnrollmentStatus.Active,
                AccessStartsAtUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync($"/api/v1/classes/{offering.Id}/batches");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var batches = await response.Content.ReadFromJsonAsync<List<PublicClassBatchResponse>>();
        Assert.NotNull(batches);
        Assert.Equal(2, batches.Count);

        // Deterministic ordering: StartsOn ASC
        Assert.Equal("Earlier Batch", batches[0].BatchName);
        Assert.Equal("Later Batch", batches[1].BatchName);

        // Verify schedule fields
        var schedule = Assert.Single(batches[0].Schedules);
        Assert.Equal("Monday", schedule.DayOfWeek);
        Assert.Equal(new TimeOnly(17, 0), schedule.StartTime);
        Assert.Equal(new TimeOnly(19, 0), schedule.EndTime);
        Assert.Equal("Asia/Colombo", schedule.TimeZoneId);
        Assert.Equal(new DateOnly(2027, 2, 1), schedule.EffectiveFrom);

        // Privacy check: raw response text must NOT leak StudentId, OrderId, or internal sensitive fields
        var rawJson = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(studentId.ToString(), rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(orderId.ToString(), rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("rowVersion", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("price", rawJson, StringComparison.OrdinalIgnoreCase);
    }
}
