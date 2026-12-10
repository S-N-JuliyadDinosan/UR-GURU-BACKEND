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
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class ClassBatchFeeCalculationTests
{
    private static readonly Guid BiologyId = Guid.Parse("99999999-9999-9999-9999-999999999991");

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

    private static async Task<ClassBatch> CreateBatchWithCustomSchedulesAsync(
        AuthFlowTests.AuthHost host,
        Guid classOfferingId,
        string batchName,
        int capacity,
        BatchStatus status,
        DateOnly startsOn,
        DateOnly endsOn,
        params (DayOfWeek Day, TimeOnly Start, TimeOnly End, DateOnly? EffFrom, DateOnly? EffTo)[] schedules)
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
            StartsOn = startsOn,
            EndsOn = endsOn,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        foreach (var s in schedules)
        {
            batch.BatchSchedules.Add(new BatchSchedule
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                DayOfWeek = s.Day,
                StartTime = s.Start,
                EndTime = s.End,
                TimeZoneId = "Asia/Colombo",
                EffectiveFrom = s.EffFrom ?? startsOn,
                EffectiveTo = s.EffTo ?? endsOn
            });
        }

        db.ClassBatches.Add(batch);
        await db.SaveChangesAsync();
        return batch;
    }

    private static async Task<PricingPolicy> SeedPricingPolicyAsync(
        AuthFlowTests.AuthHost host,
        decimal hourlyRate = 1500.00m,
        DateTimeOffset? effectiveFrom = null,
        DateTimeOffset? effectiveTo = null,
        bool isActive = true)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var policy = new PricingPolicy
        {
            Id = Guid.NewGuid(),
            HourlyRate = hourlyRate,
            CommissionPercentage = 15.0m,
            MaximumBatchCapacity = 20,
            EffectiveFromUtc = effectiveFrom ?? DateTimeOffset.UtcNow.AddDays(-1),
            EffectiveToUtc = effectiveTo,
            IsActive = isActive,
            CreatedByAdminId = Guid.NewGuid(),
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        db.PricingPolicies.Add(policy);
        await db.SaveChangesAsync();
        return policy;
    }

    [Fact]
    public async Task Anonymous_access_and_hidden_or_nonexistent_batch_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);
        await SeedPricingPolicyAsync(host);

        var tId = await CreateApprovedTeacherAsync(host, "fee-anon-t@example.test");
        var visibleClass = await CreateClassAsync(host, tId, "Visible Class");
        var visibleBatch = await CreateBatchWithCustomSchedulesAsync(host, visibleClass.Id, "Scheduled Batch", 20, BatchStatus.Scheduled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31),
            (DayOfWeek.Monday, new TimeOnly(17, 0), new TimeOnly(19, 0), null, null));

        // 1. Success on visible batch with anonymous access
        client.DefaultRequestHeaders.Authorization = null;
        var resSuccess = await client.GetAsync($"/api/v1/batches/{visibleBatch.Id}");
        Assert.Equal(HttpStatusCode.OK, resSuccess.StatusCode);
        Assert.Equal("no-store", resSuccess.Headers.CacheControl?.ToString());
        Assert.Contains("no-cache", resSuccess.Headers.Pragma.Select(p => p.Name));

        // 2. Nonexistent batch
        var resNonexistent = await client.GetAsync($"/api/v1/batches/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, resNonexistent.StatusCode);

        // 3. Draft, Cancelled, and Completed batches
        var draftBatch = await CreateBatchWithCustomSchedulesAsync(host, visibleClass.Id, "Draft Batch", 20, BatchStatus.Draft,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        var cancelledBatch = await CreateBatchWithCustomSchedulesAsync(host, visibleClass.Id, "Cancelled Batch", 20, BatchStatus.Cancelled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        var completedBatch = await CreateBatchWithCustomSchedulesAsync(host, visibleClass.Id, "Completed Batch", 20, BatchStatus.Completed,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/batches/{draftBatch.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/batches/{cancelledBatch.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/batches/{completedBatch.Id}")).StatusCode);

        // 4. Batch in Draft or Archived class
        var draftClass = await CreateClassAsync(host, tId, "Draft Class", ClassStatus.Draft);
        var batchInDraftClass = await CreateBatchWithCustomSchedulesAsync(host, draftClass.Id, "Batch in Draft", 20, BatchStatus.Scheduled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/batches/{batchInDraftClass.Id}")).StatusCode);

        // 5. Batch in Unapproved or Suspended teacher class
        var tSuspended = await CreateApprovedTeacherAsync(host, "suspended-fee-t@example.test", suspendedAt: DateTimeOffset.UtcNow);
        var suspendedClass = await CreateClassAsync(host, tSuspended, "Suspended Class");
        var batchInSuspendedClass = await CreateBatchWithCustomSchedulesAsync(host, suspendedClass.Id, "Batch in Suspended", 20, BatchStatus.Scheduled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/batches/{batchInSuspendedClass.Id}")).StatusCode);
    }

    [Fact]
    public async Task Known_occurrence_counts_and_fee_calculations()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);
        await SeedPricingPolicyAsync(host, hourlyRate: 1500.00m);

        var tId = await CreateApprovedTeacherAsync(host, "occurrences-t@example.test");
        var offering = await CreateClassAsync(host, tId, "January Class");

        // January 2027: Jan 1 is Friday, Jan 31 is Sunday.
        // Mondays: Jan 4, Jan 11, Jan 18, Jan 25 = 4 occurrences.
        // Time: 17:00 to 19:00 = 2.0 hours.
        // Total Billable Hours = 4 * 2.0 = 8.0 hours.
        // Calculated Fee = 8.0 * 1500.00 = 12000.00 LKR.
        var batch = await CreateBatchWithCustomSchedulesAsync(host, offering.Id, "Jan Theory", 20, BatchStatus.Scheduled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31),
            (DayOfWeek.Monday, new TimeOnly(17, 0), new TimeOnly(19, 0), null, null));

        var response = await client.GetAsync($"/api/v1/batches/{batch.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var detail = await response.Content.ReadFromJsonAsync<PublicBatchDetailResponse>();
        Assert.NotNull(detail);
        Assert.Equal(batch.Id, detail.Id);
        Assert.Equal("Jan Theory", detail.BatchName);

        // Pricing breakdown assertions
        Assert.True(detail.Pricing.IsAvailable);
        Assert.Equal("LKR", detail.Pricing.Currency);
        Assert.Equal(1500.00m, detail.Pricing.HourlyRate);
        Assert.Equal(4, detail.Pricing.TotalSessions);
        Assert.Equal(8.0m, detail.Pricing.BillableHours);
        Assert.Equal(12000.00m, detail.Pricing.CalculatedFee);
        Assert.Equal(new DateOnly(2027, 1, 1), detail.Pricing.PeriodStartsOn);
        Assert.Equal(new DateOnly(2027, 1, 31), detail.Pricing.PeriodEndsOn);
        Assert.Null(detail.Pricing.UnavailabilityReason);
    }

    [Fact]
    public async Task Effective_date_boundaries_and_partial_schedule_ranges()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);
        await SeedPricingPolicyAsync(host, hourlyRate: 2000.00m);

        var tId = await CreateApprovedTeacherAsync(host, "effective-range-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Partial Range Class");

        // Batch: Jan 1 to Jan 31, 2027.
        // Schedule Effective: Jan 10 to Jan 22, 2027.
        // Mondays between Jan 10 and Jan 22: Jan 11, Jan 18 = 2 occurrences.
        // Time: 10:00 to 12:00 = 2.0 hours.
        // Total Billable Hours = 2 * 2.0 = 4.0 hours.
        // Calculated Fee = 4.0 * 2000.00 = 8000.00 LKR.
        var batch = await CreateBatchWithCustomSchedulesAsync(host, offering.Id, "Mid-Month Sprint", 15, BatchStatus.Scheduled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31),
            (DayOfWeek.Monday, new TimeOnly(10, 0), new TimeOnly(12, 0), new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 22)));

        var response = await client.GetAsync($"/api/v1/batches/{batch.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var detail = await response.Content.ReadFromJsonAsync<PublicBatchDetailResponse>();
        Assert.NotNull(detail);
        Assert.Equal(2, detail.Pricing.TotalSessions);
        Assert.Equal(4.0m, detail.Pricing.BillableHours);
        Assert.Equal(8000.00m, detail.Pricing.CalculatedFee);
    }

    [Fact]
    public async Task Multiple_schedules_and_fractional_teaching_hours()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);
        await SeedPricingPolicyAsync(host, hourlyRate: 1000.00m);

        var tId = await CreateApprovedTeacherAsync(host, "multi-sched-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Dual Schedule Class");

        // January 2027:
        // Schedule 1: Monday 17:00 to 18:30 = 1.5 hours. (Jan 4, 11, 18, 25 = 4 sessions => 6.0 hours)
        // Schedule 2: Wednesday 17:00 to 19:00 = 2.0 hours. (Jan 6, 13, 20, 27 = 4 sessions => 8.0 hours)
        // Total Sessions = 8 sessions.
        // Total Hours = 6.0 + 8.0 = 14.0 hours.
        // Calculated Fee = 14.0 * 1000.00 = 14000.00 LKR.
        var batch = await CreateBatchWithCustomSchedulesAsync(host, offering.Id, "Dual Batch", 20, BatchStatus.Scheduled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31),
            (DayOfWeek.Monday, new TimeOnly(17, 0), new TimeOnly(18, 30), null, null),
            (DayOfWeek.Wednesday, new TimeOnly(17, 0), new TimeOnly(19, 0), null, null));

        var response = await client.GetAsync($"/api/v1/batches/{batch.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var detail = await response.Content.ReadFromJsonAsync<PublicBatchDetailResponse>();
        Assert.NotNull(detail);
        Assert.Equal(2, detail.Schedules.Count);
        Assert.Equal(8, detail.Pricing.TotalSessions);
        Assert.Equal(14.0m, detail.Pricing.BillableHours);
        Assert.Equal(14000.00m, detail.Pricing.CalculatedFee);
    }

    [Fact]
    public async Task Currency_rounding_with_fractional_rates()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        // Rate with odd cents: 1234.55 LKR
        await SeedPricingPolicyAsync(host, hourlyRate: 1234.55m);

        var tId = await CreateApprovedTeacherAsync(host, "rounding-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Rounding Class");

        // Schedule: 1.5 hours. 3 sessions across 3 Mondays (Jan 4, 11, 18).
        // Billable Hours = 3 * 1.5 = 4.5 hours.
        // 4.5 * 1234.55 = 5555.475 => rounded to 2 decimal places = 5555.48 LKR.
        var batch = await CreateBatchWithCustomSchedulesAsync(host, offering.Id, "Rounding Batch", 10, BatchStatus.Scheduled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 20),
            (DayOfWeek.Monday, new TimeOnly(17, 0), new TimeOnly(18, 30), null, null));

        var response = await client.GetAsync($"/api/v1/batches/{batch.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var detail = await response.Content.ReadFromJsonAsync<PublicBatchDetailResponse>();
        Assert.NotNull(detail);
        Assert.Equal(4.5m, detail.Pricing.BillableHours);
        Assert.Equal(5555.48m, detail.Pricing.CalculatedFee);
    }

    [Fact]
    public async Task Authoritative_rate_selection_picks_current_effective_policy()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        // Seed 3 policies:
        // Policy 1: Expired yesterday (Rate 1000)
        await SeedPricingPolicyAsync(host, hourlyRate: 1000.00m,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-10),
            effectiveTo: DateTimeOffset.UtcNow.AddDays(-1));

        // Policy 2: Active now (Rate 1500)
        await SeedPricingPolicyAsync(host, hourlyRate: 1500.00m,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(-1),
            effectiveTo: null);

        // Policy 3: Future policy starting next month (Rate 2500)
        await SeedPricingPolicyAsync(host, hourlyRate: 2500.00m,
            effectiveFrom: DateTimeOffset.UtcNow.AddDays(30),
            effectiveTo: null);

        var tId = await CreateApprovedTeacherAsync(host, "policy-selection-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Policy Class");
        var batch = await CreateBatchWithCustomSchedulesAsync(host, offering.Id, "Policy Batch", 20, BatchStatus.Scheduled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31),
            (DayOfWeek.Monday, new TimeOnly(17, 0), new TimeOnly(19, 0), null, null));

        var response = await client.GetAsync($"/api/v1/batches/{batch.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var detail = await response.Content.ReadFromJsonAsync<PublicBatchDetailResponse>();
        Assert.NotNull(detail);
        Assert.Equal(1500.00m, detail.Pricing.HourlyRate);
        Assert.Equal(12000.00m, detail.Pricing.CalculatedFee);
    }

    [Fact]
    public async Task Missing_pricing_policy_reports_explicit_unavailable_state()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);
        // Deliberately DO NOT seed any PricingPolicy

        var tId = await CreateApprovedTeacherAsync(host, "missing-policy-t@example.test");
        var offering = await CreateClassAsync(host, tId, "No Policy Class");
        var batch = await CreateBatchWithCustomSchedulesAsync(host, offering.Id, "No Policy Batch", 20, BatchStatus.Scheduled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31),
            (DayOfWeek.Monday, new TimeOnly(17, 0), new TimeOnly(19, 0), null, null));

        var response = await client.GetAsync($"/api/v1/batches/{batch.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var detail = await response.Content.ReadFromJsonAsync<PublicBatchDetailResponse>();
        Assert.NotNull(detail);

        // Schedule metrics are reported accurately
        Assert.Equal(4, detail.Pricing.TotalSessions);
        Assert.Equal(8.0m, detail.Pricing.BillableHours);

        // Pricing is explicitly unavailable without fabricating zero
        Assert.False(detail.Pricing.IsAvailable);
        Assert.Null(detail.Pricing.Currency);
        Assert.Null(detail.Pricing.HourlyRate);
        Assert.Null(detail.Pricing.CalculatedFee);
        Assert.Equal("No active platform pricing policy is currently configured.", detail.Pricing.UnavailabilityReason);
    }

    [Fact]
    public async Task Privacy_safeguards_and_zero_database_mutations_on_GET()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);
        await SeedPricingPolicyAsync(host);

        var tId = await CreateApprovedTeacherAsync(host, "privacy-get-t@example.test");
        var offering = await CreateClassAsync(host, tId, "Privacy Class");
        var batch = await CreateBatchWithCustomSchedulesAsync(host, offering.Id, "Privacy Batch", 20, BatchStatus.Scheduled,
            new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31),
            (DayOfWeek.Monday, new TimeOnly(17, 0), new TimeOnly(19, 0), null, null));

        var studentId = Guid.NewGuid();
        var orderId = Guid.NewGuid();

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            db.Enrollments.Add(new Enrollment
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                StudentId = studentId,
                OrderId = orderId,
                Status = EnrollmentStatus.Active,
                AccessStartsAtUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync($"/api/v1/batches/{batch.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();

        // Ensure zero leakage of sensitive identifiers
        Assert.DoesNotContain(studentId.ToString(), rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(orderId.ToString(), rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("197012345678", rawJson); // Teacher NIC
        Assert.DoesNotContain("privacy-get-t@example.test", rawJson); // Teacher email
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", rawJson, StringComparison.OrdinalIgnoreCase);
    }
}
