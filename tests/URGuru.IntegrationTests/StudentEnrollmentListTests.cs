using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class StudentEnrollmentListTests
{
    private static readonly Guid BiologyId = Guid.Parse("11111111-2222-3333-4444-555555555551");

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

    private static async Task<(ApplicationUser User, StudentProfile Profile, string Token)> CreateStudentWithTokenAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        string email,
        string password = "Valid!StudentPass123",
        bool isActive = true,
        DateTimeOffset? suspendedAt = null)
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
                FullName = "Student " + email,
                EmailConfirmed = true,
                IsActive = isActive,
                SuspendedAtUtc = suspendedAt
            };
            await userManager.CreateAsync(user, password);
            await userManager.AddToRoleAsync(user, UserRoles.Student);

            var profile = new StudentProfile
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Grade = 12,
                Medium = "Tamil"
            };
            db.StudentProfiles.Add(profile);
            await db.SaveChangesAsync();

            var token = await AuthFlowTests.Login(client, email, password);
            return (user, profile, token.AccessToken);
        }
    }

    private static async Task<(ClassOffering Offering, ClassBatch Batch)> CreateTeacherClassAndBatchAsync(
        AuthFlowTests.AuthHost host,
        string teacherEmail,
        string classTitle = "A/L Biology",
        ClassStatus classStatus = ClassStatus.Published,
        BatchStatus batchStatus = BatchStatus.Scheduled)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = teacherEmail,
            Email = teacherEmail,
            FullName = "Prof. Perera",
            EmailConfirmed = true,
            IsActive = true
        };
        db.Users.Add(user);

        var profile = new TeacherProfile
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Headline = "Chief Bio Guru",
            Bio = "30 years teaching A/L",
            NicNumber = "197012345678",
            VerificationStatus = VerificationStatus.Approved,
            VerifiedAtUtc = DateTimeOffset.UtcNow
        };
        db.TeacherProfiles.Add(profile);

        var offering = new ClassOffering
        {
            Id = Guid.NewGuid(),
            TeacherProfileId = profile.Id,
            Title = classTitle,
            Description = "Comprehensive preparation.",
            Grade = 12,
            Medium = "Tamil",
            Status = classStatus,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        offering.ClassSubjects.Add(new ClassSubject { ClassOfferingId = offering.Id, SubjectId = BiologyId });
        db.ClassOfferings.Add(offering);

        var batch = new ClassBatch
        {
            Id = Guid.NewGuid(),
            ClassOfferingId = offering.Id,
            BatchName = "Theory Batch 1",
            Capacity = 20,
            Status = batchStatus,
            StartsOn = new DateOnly(2027, 1, 1),
            EndsOn = new DateOnly(2027, 12, 31),
            CreatedAtUtc = DateTimeOffset.UtcNow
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
        return (offering, batch);
    }

    private static async Task<Enrollment> CreateEnrollmentAsync(
        AuthFlowTests.AuthHost host,
        Guid studentProfileId,
        Guid batchId,
        EnrollmentStatus status = EnrollmentStatus.Active,
        DateTimeOffset? enrolledAt = null,
        DateTimeOffset? accessStartsAt = null,
        DateTimeOffset? accessEndsAt = null,
        Guid? orderId = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var enrollment = new Enrollment
        {
            Id = Guid.NewGuid(),
            StudentId = studentProfileId,
            BatchId = batchId,
            OrderId = orderId,
            Status = status,
            EnrolledAtUtc = enrolledAt ?? DateTimeOffset.UtcNow,
            AccessStartsAtUtc = accessStartsAt ?? DateTimeOffset.UtcNow.AddDays(-1),
            AccessEndsAtUtc = accessEndsAt
        };

        db.Enrollments.Add(enrollment);
        await db.SaveChangesAsync();
        return enrollment;
    }

    [Fact]
    public async Task Anonymous_returns_401_and_teacher_returns_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        // 1. Anonymous
        client.DefaultRequestHeaders.Authorization = null;
        var anonRes = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.Unauthorized, anonRes.StatusCode);

        // 2. Teacher token
        const string teacherEmail = "teacher-role-check@example.test";
        var regTeacher = new RegisterTeacherRequest(teacherEmail, "Valid!Pass123", "Teacher Role Tester", "901234567V", null);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher", regTeacher)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(teacherEmail, host.Email.VerificationToken!))).StatusCode);

        var teacherToken = await AuthFlowTests.Login(client, teacherEmail, "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken.AccessToken);

        var teacherRes = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.Forbidden, teacherRes.StatusCode);
    }

    [Fact]
    public async Task Missing_student_profile_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, profile, token) = await CreateStudentWithTokenAsync(host, client, "no-profile@example.test");

        // Delete the profile to simulate missing StudentProfile
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var p = await db.StudentProfiles.FindAsync(profile.Id);
            if (p != null)
            {
                db.StudentProfiles.Remove(p);
                await db.SaveChangesAsync();
            }
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Inactive_or_suspended_student_user_is_blocked()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (user, _, token) = await CreateStudentWithTokenAsync(host, client, "suspended-student@example.test");

        // Suspend the user
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var u = await db.Users.FindAsync(user.Id);
            if (u != null)
            {
                u.SuspendedAtUtc = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync();
            }
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Empty_results_returns_200_with_empty_paged_collection()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, _, token) = await CreateStudentWithTokenAsync(host, client, "empty-enrollments@example.test");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Cache headers
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-cache", response.Headers.Pragma.Select(p => p.Name));

        var result = await response.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(result);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(0, result.TotalPages);
        Assert.Equal(1, result.Page);
        Assert.Equal(20, result.PageSize);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task Correct_student_identity_mapping_and_strict_isolation_between_two_students()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, studentA, tokenA) = await CreateStudentWithTokenAsync(host, client, "student-a@example.test");
        var (_, studentB, tokenB) = await CreateStudentWithTokenAsync(host, client, "student-b@example.test");

        var (_, batch1) = await CreateTeacherClassAndBatchAsync(host, "teacher-iso1@example.test", "Class 1");
        var (_, batch2) = await CreateTeacherClassAndBatchAsync(host, "teacher-iso2@example.test", "Class 2");

        var enrollmentA = await CreateEnrollmentAsync(host, studentA.Id, batch1.Id);
        var enrollmentB = await CreateEnrollmentAsync(host, studentB.Id, batch2.Id);

        // Student A requests
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var resA = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, resA.StatusCode);
        var listA = await resA.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(listA);
        Assert.Single(listA.Items);
        Assert.Equal(enrollmentA.Id, listA.Items[0].Id);
        Assert.Equal("Class 1", listA.Items[0].Class.Title);

        // Student B requests
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);
        var resB = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, resB.StatusCode);
        var listB = await resB.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(listB);
        Assert.Single(listB.Items);
        Assert.Equal(enrollmentB.Id, listB.Items[0].Id);
        Assert.Equal("Class 2", listB.Items[0].Class.Title);
    }

    [Fact]
    public async Task Pagination_status_filter_invalid_input_and_deterministic_ordering()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, student, token) = await CreateStudentWithTokenAsync(host, client, "filter-page@example.test");
        var (_, batch) = await CreateTeacherClassAndBatchAsync(host, "teacher-filter@example.test");

        var baseTime = DateTimeOffset.UtcNow;
        var e1 = await CreateEnrollmentAsync(host, student.Id, batch.Id, EnrollmentStatus.Active, enrolledAt: baseTime.AddHours(-3));
        var e2 = await CreateEnrollmentAsync(host, student.Id, batch.Id, EnrollmentStatus.Pending, enrolledAt: baseTime.AddHours(-1));
        var e3 = await CreateEnrollmentAsync(host, student.Id, batch.Id, EnrollmentStatus.Active, enrolledAt: baseTime);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Deterministic ordering: Newest first (e3, e2, e1)
        var allRes = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, allRes.StatusCode);
        var allData = await allRes.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(allData);
        Assert.Equal(3, allData.TotalCount);
        Assert.Equal([e3.Id, e2.Id, e1.Id], allData.Items.Select(x => x.Id));

        // 2. Status filter: Active only (e3, e1)
        var activeRes = await client.GetAsync("/api/v1/students/me/enrollments?status=Active");
        Assert.Equal(HttpStatusCode.OK, activeRes.StatusCode);
        var activeData = await activeRes.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(activeData);
        Assert.Equal(2, activeData.TotalCount);
        Assert.All(activeData.Items, item => Assert.Equal("Active", item.Status));

        // 3. Status filter: Invalid status -> 400
        var invalidStatusRes = await client.GetAsync("/api/v1/students/me/enrollments?status=Bogus");
        Assert.Equal(HttpStatusCode.BadRequest, invalidStatusRes.StatusCode);

        // 4. Pagination: page 1 with pageSize 2
        var p1Res = await client.GetAsync("/api/v1/students/me/enrollments?page=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, p1Res.StatusCode);
        var p1Data = await p1Res.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(p1Data);
        Assert.Equal(2, p1Data.Items.Count);
        Assert.Equal(3, p1Data.TotalCount);
        Assert.Equal(2, p1Data.TotalPages);

        // 5. Invalid pagination: page 0 or pageSize > 100 -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/students/me/enrollments?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/students/me/enrollments?pageSize=101")).StatusCode);
    }

    [Fact]
    public async Task Historical_records_remain_visible_for_archived_cancelled_completed_classes_batches()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, student, token) = await CreateStudentWithTokenAsync(host, client, "history-student@example.test");

        // Batch in an Archived class
        var (archivedOffering, bArchived) = await CreateTeacherClassAndBatchAsync(host, "t-archived@example.test", "Archived Class",
            classStatus: ClassStatus.Archived, batchStatus: BatchStatus.Completed);
        var eArchived = await CreateEnrollmentAsync(host, student.Id, bArchived.Id, EnrollmentStatus.Completed);

        // Batch that was Cancelled
        var (offering2, bCancelled) = await CreateTeacherClassAndBatchAsync(host, "t-cancelled@example.test", "Cancelled Batch Class",
            classStatus: ClassStatus.Published, batchStatus: BatchStatus.Cancelled);
        var eCancelled = await CreateEnrollmentAsync(host, student.Id, bCancelled.Id, EnrollmentStatus.Active);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = await response.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(data);
        Assert.Equal(2, data.TotalCount);

        var ids = data.Items.Select(x => x.Id).ToHashSet();
        Assert.Contains(eArchived.Id, ids);
        Assert.Contains(eCancelled.Id, ids);

        // Verify status fields are accurately exposed
        var archivedItem = data.Items.First(x => x.Id == eArchived.Id);
        Assert.Equal("Archived", archivedItem.Class.Status);
        Assert.Equal("Completed", archivedItem.Batch.Status);

        var cancelledItem = data.Items.First(x => x.Id == eCancelled.Id);
        Assert.Equal("Cancelled", cancelledItem.Batch.Status);
    }

    [Fact]
    public async Task Access_dates_and_status_accurately_derive_IsAccessActive()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, student, token) = await CreateStudentWithTokenAsync(host, client, "entitlement-student@example.test");
        var (_, activeBatch) = await CreateTeacherClassAndBatchAsync(host, "t-active@example.test", "Active Class", batchStatus: BatchStatus.Scheduled);
        var (_, cancelledBatch) = await CreateTeacherClassAndBatchAsync(host, "t-canc@example.test", "Canc Class", batchStatus: BatchStatus.Cancelled);

        var now = DateTimeOffset.UtcNow;
        Guid paidOrderId;

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var policy = new PricingPolicy
            {
                Id = Guid.NewGuid(),
                CreatedByAdminId = Guid.NewGuid(),
                HourlyRate = 1000m,
                CommissionPercentage = 10m,
                IsActive = true
            };
            db.PricingPolicies.Add(policy);

            var paidOrder = new Order
            {
                Id = Guid.NewGuid(),
                StudentId = student.Id,
                BatchId = activeBatch.Id,
                PricingPolicyId = policy.Id,
                HourlyRateSnapshot = 1000m,
                BillableHoursSnapshot = 2m,
                Amount = 2000m,
                CurrencyCode = "LKR",
                Status = OrderStatus.Paid
            };
            db.Orders.Add(paidOrder);
            paidOrderId = paidOrder.Id;
            await db.SaveChangesAsync();
        }

        // 1. Active within window with verified paid order -> IsAccessActive == true
        var eValid = await CreateEnrollmentAsync(host, student.Id, activeBatch.Id, EnrollmentStatus.Active,
            accessStartsAt: now.AddDays(-1), accessEndsAt: now.AddDays(30), orderId: paidOrderId);

        // 2. Active but access starts in future -> IsAccessActive == false
        var eFuture = await CreateEnrollmentAsync(host, student.Id, activeBatch.Id, EnrollmentStatus.Active,
            accessStartsAt: now.AddDays(5), accessEndsAt: now.AddDays(35), orderId: paidOrderId);

        // 3. Active but access expired -> IsAccessActive == false
        var eExpired = await CreateEnrollmentAsync(host, student.Id, activeBatch.Id, EnrollmentStatus.Active,
            accessStartsAt: now.AddDays(-30), accessEndsAt: now.AddDays(-1), orderId: paidOrderId);

        // 4. Active within window BUT batch is Cancelled -> IsAccessActive == false
        var eBatchCancelled = await CreateEnrollmentAsync(host, student.Id, cancelledBatch.Id, EnrollmentStatus.Active,
            accessStartsAt: now.AddDays(-1), accessEndsAt: now.AddDays(30), orderId: paidOrderId);

        // 5. Pending status within window -> IsAccessActive == false
        var ePending = await CreateEnrollmentAsync(host, student.Id, activeBatch.Id, EnrollmentStatus.Pending,
            accessStartsAt: now.AddDays(-1), accessEndsAt: now.AddDays(30), orderId: paidOrderId);

        // 6. Active within window BUT missing OrderId (fail closed on unverified/missing order) -> IsAccessActive == false
        var eMissingOrder = await CreateEnrollmentAsync(host, student.Id, activeBatch.Id, EnrollmentStatus.Active,
            accessStartsAt: now.AddDays(-1), accessEndsAt: now.AddDays(30), orderId: null);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = await response.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(data);
        var itemsById = data.Items.ToDictionary(x => x.Id);

        Assert.True(itemsById[eValid.Id].IsAccessActive);
        Assert.False(itemsById[eFuture.Id].IsAccessActive);
        Assert.False(itemsById[eExpired.Id].IsAccessActive);
        Assert.False(itemsById[eBatchCancelled.Id].IsAccessActive);
        Assert.False(itemsById[ePending.Id].IsAccessActive);
        Assert.False(itemsById[eMissingOrder.Id].IsAccessActive);
    }

    [Fact]
    public async Task Privacy_safeguards_and_cache_headers()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (user, student, token) = await CreateStudentWithTokenAsync(host, client, "privacy-student@example.test");
        var (_, batch) = await CreateTeacherClassAndBatchAsync(host, "t-privacy@example.test");
        var enrollment = await CreateEnrollmentAsync(host, student.Id, batch.Id);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();

        // Ensure zero leakage of sensitive identifiers
        Assert.DoesNotContain(student.Id.ToString(), rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(user.Id.ToString(), rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("197012345678", rawJson); // Teacher NIC
        Assert.DoesNotContain("t-privacy@example.test", rawJson); // Teacher email
        Assert.DoesNotContain("orderId", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", rawJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Order_payment_status_is_enforced_in_IsAccessActive()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, student, token) = await CreateStudentWithTokenAsync(host, client, "paid-order-student@example.test");
        var (_, batch) = await CreateTeacherClassAndBatchAsync(host, "t-paid@example.test");

        var now = DateTimeOffset.UtcNow;
        Guid paidOrderId;
        Guid pendingOrderId;

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

            var policy = new PricingPolicy
            {
                Id = Guid.NewGuid(),
                CreatedByAdminId = Guid.NewGuid(),
                HourlyRate = 1000m,
                CommissionPercentage = 10m,
                IsActive = true
            };
            db.PricingPolicies.Add(policy);

            var paidOrder = new Order
            {
                Id = Guid.NewGuid(),
                StudentId = student.Id,
                BatchId = batch.Id,
                PricingPolicyId = policy.Id,
                HourlyRateSnapshot = 1000m,
                BillableHoursSnapshot = 2m,
                Amount = 2000m,
                CurrencyCode = "LKR",
                Status = OrderStatus.Paid
            };
            db.Orders.Add(paidOrder);
            paidOrderId = paidOrder.Id;

            var pendingOrder = new Order
            {
                Id = Guid.NewGuid(),
                StudentId = student.Id,
                BatchId = batch.Id,
                PricingPolicyId = policy.Id,
                HourlyRateSnapshot = 1000m,
                BillableHoursSnapshot = 2m,
                Amount = 2000m,
                CurrencyCode = "LKR",
                Status = OrderStatus.Pending
            };
            db.Orders.Add(pendingOrder);
            pendingOrderId = pendingOrder.Id;

            await db.SaveChangesAsync();
        }

        // 1. Active enrollment with OrderStatus.Paid -> IsAccessActive == true
        var ePaid = await CreateEnrollmentAsync(host, student.Id, batch.Id, EnrollmentStatus.Active,
            accessStartsAt: now.AddDays(-1), accessEndsAt: now.AddDays(30), orderId: paidOrderId);

        // 2. Active enrollment with OrderStatus.Pending -> IsAccessActive == false
        var ePending = await CreateEnrollmentAsync(host, student.Id, batch.Id, EnrollmentStatus.Active,
            accessStartsAt: now.AddDays(-1), accessEndsAt: now.AddDays(30), orderId: pendingOrderId);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = await response.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(data);
        var itemsById = data.Items.ToDictionary(x => x.Id);

        Assert.True(itemsById[ePaid.Id].IsAccessActive);
        Assert.False(itemsById[ePending.Id].IsAccessActive);
    }

    [Fact]
    public async Task Schedule_timezone_is_included_and_aligned()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, student, token) = await CreateStudentWithTokenAsync(host, client, "sched-tz-student@example.test");
        var (_, batch) = await CreateTeacherClassAndBatchAsync(host, "t-sched-tz@example.test");
        await CreateEnrollmentAsync(host, student.Id, batch.Id);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/students/me/enrollments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = await response.Content.ReadFromJsonAsync<PagedResult<StudentEnrollmentResponse>>();
        Assert.NotNull(data);
        var enrollment = Assert.Single(data.Items);
        var schedule = Assert.Single(enrollment.Batch.Schedules);

        Assert.Equal("Asia/Colombo", schedule.TimeZoneId);
        Assert.Equal(DayOfWeek.Monday.ToString(), schedule.DayOfWeek);
    }
}
