using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Classes;
using URGuru.Api.Persistence;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public class TeacherBatchStudentRosterTests
{
    private static readonly Guid BiologyId = Guid.Parse("01934b12-0001-7000-8000-000000000001");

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

    private static async Task<(ApplicationUser User, TeacherProfile Profile, string Token)> CreateTeacherWithTokenAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        string email,
        string password = "Valid!Teacher123",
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
                FullName = "Prof. " + email,
                EmailConfirmed = true,
                IsActive = isActive,
                SuspendedAtUtc = suspendedAt
            };
            await userManager.CreateAsync(user, password);
            await userManager.AddToRoleAsync(user, UserRoles.Teacher);

            var profile = new TeacherProfile
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Headline = "Senior Lecturer",
                Bio = "Experienced A/L teacher",
                NicNumber = "1980" + Guid.NewGuid().ToString("N")[..8],
                VerificationStatus = VerificationStatus.Approved,
                VerifiedAtUtc = DateTimeOffset.UtcNow
            };
            db.TeacherProfiles.Add(profile);
            await db.SaveChangesAsync();

            var token = await AuthFlowTests.Login(client, email, password);
            return (user, profile, token.AccessToken);
        }
    }

    private static async Task<(ApplicationUser User, StudentProfile Profile)> CreateStudentAsync(
        AuthFlowTests.AuthHost host,
        string email,
        string fullName = "Student User")
    {
        using var scope = host.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = fullName,
            EmailConfirmed = true,
            IsActive = true
        };
        await userManager.CreateAsync(user, "Valid!Pass123");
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

        return (user, profile);
    }

    private static async Task<(ClassOffering Offering, ClassBatch Batch)> CreateClassAndBatchAsync(
        AuthFlowTests.AuthHost host,
        Guid teacherProfileId,
        string classTitle = "Combined Mathematics",
        ClassStatus classStatus = ClassStatus.Published,
        BatchStatus batchStatus = BatchStatus.Scheduled)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var offering = new ClassOffering
        {
            Id = Guid.NewGuid(),
            TeacherProfileId = teacherProfileId,
            Title = classTitle,
            Description = "Comprehensive theory & revision.",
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
            BatchName = "Batch A",
            Capacity = 20,
            Status = batchStatus,
            StartsOn = new DateOnly(2027, 1, 1),
            EndsOn = new DateOnly(2027, 6, 30),
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        batch.BatchSchedules.Add(new BatchSchedule
        {
            Id = Guid.NewGuid(),
            BatchId = batch.Id,
            DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(10, 0),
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
    public async Task Anonymous_request_returns_401()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var response = await client.GetAsync($"/api/v1/teacher/batches/{Guid.NewGuid()}/students");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Non_teacher_role_returns_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        // Student attempt
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var studentUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "student-roster@example.test",
                Email = "student-roster@example.test",
                FullName = "Student Test",
                EmailConfirmed = true,
                IsActive = true
            };
            await userManager.CreateAsync(studentUser, "Student!Pass123");
            await userManager.AddToRoleAsync(studentUser, UserRoles.Student);
        }

        var studentToken = await AuthFlowTests.Login(client, "student-roster@example.test", "Student!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken.AccessToken);

        var response = await client.GetAsync($"/api/v1/teacher/batches/{Guid.NewGuid()}/students");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Inactive_or_suspended_teacher_is_blocked()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (user, _, token) = await CreateTeacherWithTokenAsync(host, client, "suspended-teacher@example.test");

        // Suspend teacher account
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
        var response = await client.GetAsync($"/api/v1/teacher/batches/{Guid.NewGuid()}/students");
        Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Missing_teacher_profile_cannot_access_student_roster()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        // Create user with Teacher role but deliberately DO NOT create TeacherProfile
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "no-tp@example.test",
                Email = "no-tp@example.test",
                FullName = "Teacher Without Profile",
                EmailConfirmed = true,
                IsActive = true
            };
            await userManager.CreateAsync(user, "Valid!Teacher123");
            await userManager.AddToRoleAsync(user, UserRoles.Teacher);
        }

        var token = await AuthFlowTests.Login(client, "no-tp@example.test", "Valid!Teacher123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var response = await client.GetAsync($"/api/v1/teacher/batches/{Guid.NewGuid()}/students");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Nonexistent_batch_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, _, token) = await CreateTeacherWithTokenAsync(host, client, "t-nonexistent@example.test");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync($"/api/v1/teacher/batches/{Guid.NewGuid()}/students");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Two_teacher_ownership_isolation_returns_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, teacherA, tokenA) = await CreateTeacherWithTokenAsync(host, client, "teacherA@example.test");
        var (_, teacherB, _) = await CreateTeacherWithTokenAsync(host, client, "teacherB@example.test");

        // Teacher B creates a batch
        var (_, batchB) = await CreateClassAndBatchAsync(host, teacherB.Id, "Teacher B Class");

        // Teacher A attempts to access Teacher B's batch roster
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var response = await client.GetAsync($"/api/v1/teacher/batches/{batchB.Id}/students");

        // Uniform 404 without leaking existence
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Empty_roster_returns_200_with_empty_paged_result()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, teacher, token) = await CreateTeacherWithTokenAsync(host, client, "empty-roster@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(host, teacher.Id, "Empty Batch Class");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = await response.Content.ReadFromJsonAsync<PagedResult<TeacherBatchStudentDto>>();
        Assert.NotNull(data);
        Assert.Empty(data.Items);
        Assert.Equal(0, data.TotalCount);
        Assert.Equal(0, data.TotalPages);
        Assert.Equal(1, data.Page);
        Assert.Equal(20, data.PageSize);
    }

    [Fact]
    public async Task Students_from_another_batch_never_appear()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, teacher, token) = await CreateTeacherWithTokenAsync(host, client, "batch-iso@example.test");
        var (_, batch1) = await CreateClassAndBatchAsync(host, teacher.Id, "Math 1");
        var (_, batch2) = await CreateClassAndBatchAsync(host, teacher.Id, "Math 2");

        var (_, s1) = await CreateStudentAsync(host, "student1@example.test", "Student One");
        var (_, s2) = await CreateStudentAsync(host, "student2@example.test", "Student Two");

        var e1 = await CreateEnrollmentAsync(host, s1.Id, batch1.Id);
        var e2 = await CreateEnrollmentAsync(host, s2.Id, batch2.Id);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Batch 1 roster should ONLY contain student 1
        var res1 = await client.GetAsync($"/api/v1/teacher/batches/{batch1.Id}/students");
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        var data1 = await res1.Content.ReadFromJsonAsync<PagedResult<TeacherBatchStudentDto>>();
        Assert.NotNull(data1);
        Assert.Single(data1.Items);
        Assert.Equal(e1.Id, data1.Items[0].EnrollmentId);
        Assert.Equal(s1.Id, data1.Items[0].StudentId);
        Assert.Equal("Student One", data1.Items[0].DisplayName);

        // Batch 2 roster should ONLY contain student 2
        var res2 = await client.GetAsync($"/api/v1/teacher/batches/{batch2.Id}/students");
        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        var data2 = await res2.Content.ReadFromJsonAsync<PagedResult<TeacherBatchStudentDto>>();
        Assert.NotNull(data2);
        Assert.Single(data2.Items);
        Assert.Equal(e2.Id, data2.Items[0].EnrollmentId);
        Assert.Equal(s2.Id, data2.Items[0].StudentId);
        Assert.Equal("Student Two", data2.Items[0].DisplayName);
    }

    [Fact]
    public async Task Reservation_only_students_are_excluded()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, teacher, token) = await CreateTeacherWithTokenAsync(host, client, "res-only@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(host, teacher.Id, "Res Class");

        var (_, enrolledStudent) = await CreateStudentAsync(host, "enrolled@example.test", "Enrolled Student");
        var (_, reservedStudent) = await CreateStudentAsync(host, "reserved@example.test", "Reserved Student");

        // Enrolled student has an Enrollment record
        var enrollment = await CreateEnrollmentAsync(host, enrolledStudent.Id, batch.Id);

        // Reserved student ONLY has a BatchSeatReservation record
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var res = new BatchSeatReservation
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                StudentId = reservedStudent.Id,
                Status = SeatReservationStatus.Pending,
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(2)
            };
            db.BatchSeatReservations.Add(res);
            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = await response.Content.ReadFromJsonAsync<PagedResult<TeacherBatchStudentDto>>();
        Assert.NotNull(data);
        Assert.Single(data.Items);
        Assert.Equal(enrollment.Id, data.Items[0].EnrollmentId);
        Assert.Equal(enrolledStudent.Id, data.Items[0].StudentId);
        Assert.DoesNotContain(data.Items, x => x.StudentId == reservedStudent.Id);
    }

    [Fact]
    public async Task Bounded_pagination_and_invalid_inputs()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, teacher, token) = await CreateTeacherWithTokenAsync(host, client, "paging-teacher@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(host, teacher.Id, "Paging Class");

        // Create 3 students
        var (_, s1) = await CreateStudentAsync(host, "p1@example.test", "Student One");
        var (_, s2) = await CreateStudentAsync(host, "p2@example.test", "Student Two");
        var (_, s3) = await CreateStudentAsync(host, "p3@example.test", "Student Three");

        await CreateEnrollmentAsync(host, s1.Id, batch.Id, enrolledAt: DateTimeOffset.UtcNow.AddMinutes(-30));
        await CreateEnrollmentAsync(host, s2.Id, batch.Id, enrolledAt: DateTimeOffset.UtcNow.AddMinutes(-20));
        await CreateEnrollmentAsync(host, s3.Id, batch.Id, enrolledAt: DateTimeOffset.UtcNow.AddMinutes(-10));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Invalid page < 1
        var badPage = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, badPage.StatusCode);

        // Invalid pageSize < 1
        var badSizeZero = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students?pageSize=0");
        Assert.Equal(HttpStatusCode.BadRequest, badSizeZero.StatusCode);

        // Invalid pageSize > 100
        var badSizeOver = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students?pageSize=101");
        Assert.Equal(HttpStatusCode.BadRequest, badSizeOver.StatusCode);

        // Invalid status filter
        var badStatus = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students?status=InvalidStatus");
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);

        // Valid pagination: page=1, pageSize=2
        var page1Res = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students?page=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, page1Res.StatusCode);
        var page1 = await page1Res.Content.ReadFromJsonAsync<PagedResult<TeacherBatchStudentDto>>();
        Assert.NotNull(page1);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);

        // Valid pagination: page=2, pageSize=2
        var page2Res = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students?page=2&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, page2Res.StatusCode);
        var page2 = await page2Res.Content.ReadFromJsonAsync<PagedResult<TeacherBatchStudentDto>>();
        Assert.NotNull(page2);
        Assert.Single(page2.Items);
    }

    [Fact]
    public async Task Status_filtering_and_deterministic_ordering()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, teacher, token) = await CreateTeacherWithTokenAsync(host, client, "filter-teacher@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(host, teacher.Id, "Filter Class");

        var (_, s1) = await CreateStudentAsync(host, "f1@example.test", "Oldest Active");
        var (_, s2) = await CreateStudentAsync(host, "f2@example.test", "Newest Active");
        var (_, s3) = await CreateStudentAsync(host, "f3@example.test", "Completed Student");

        var eOld = await CreateEnrollmentAsync(host, s1.Id, batch.Id, EnrollmentStatus.Active, enrolledAt: DateTimeOffset.UtcNow.AddDays(-5));
        var eNew = await CreateEnrollmentAsync(host, s2.Id, batch.Id, EnrollmentStatus.Active, enrolledAt: DateTimeOffset.UtcNow.AddDays(-1));
        var eComp = await CreateEnrollmentAsync(host, s3.Id, batch.Id, EnrollmentStatus.Completed, enrolledAt: DateTimeOffset.UtcNow.AddDays(-3));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Filter: status=Active -> should return only Active enrollments, newest first (eNew, then eOld)
        var activeRes = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students?status=Active");
        Assert.Equal(HttpStatusCode.OK, activeRes.StatusCode);
        var activeData = await activeRes.Content.ReadFromJsonAsync<PagedResult<TeacherBatchStudentDto>>();
        Assert.NotNull(activeData);
        Assert.Equal(2, activeData.Items.Count);
        Assert.Equal(eNew.Id, activeData.Items[0].EnrollmentId);
        Assert.Equal(eOld.Id, activeData.Items[1].EnrollmentId);

        // Filter: status=Completed -> should return only eComp
        var compRes = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students?status=Completed");
        Assert.Equal(HttpStatusCode.OK, compRes.StatusCode);
        var compData = await compRes.Content.ReadFromJsonAsync<PagedResult<TeacherBatchStudentDto>>();
        Assert.NotNull(compData);
        var single = Assert.Single(compData.Items);
        Assert.Equal(eComp.Id, single.EnrollmentId);
        Assert.Equal("Completed", single.Status);
    }

    [Fact]
    public async Task Historical_batch_and_class_status_preservation()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, teacher, token) = await CreateTeacherWithTokenAsync(host, client, "hist-teacher@example.test");

        // Class is Archived, Batch is Cancelled
        var (_, batch) = await CreateClassAndBatchAsync(
            host,
            teacher.Id,
            classTitle: "Archived History Class",
            classStatus: ClassStatus.Archived,
            batchStatus: BatchStatus.Cancelled);

        var (_, s) = await CreateStudentAsync(host, "hist-student@example.test", "Historical Student");
        var e = await CreateEnrollmentAsync(host, s.Id, batch.Id);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students");

        // Teacher still has full access to historical roster records
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = await response.Content.ReadFromJsonAsync<PagedResult<TeacherBatchStudentDto>>();
        Assert.NotNull(data);
        var item = Assert.Single(data.Items);
        Assert.Equal(e.Id, item.EnrollmentId);
        Assert.Equal(s.Id, item.StudentId);
        Assert.Equal("Historical Student", item.DisplayName);
    }

    [Fact]
    public async Task Strict_student_privacy_preservation_and_cache_headers()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, teacher, token) = await CreateTeacherWithTokenAsync(host, client, "privacy-teacher@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(host, teacher.Id, "Privacy Class");

        var (studentUser, studentProfile) = await CreateStudentAsync(host, "student-priv@example.test", "Safe Display Name");
        var enrollment = await CreateEnrollmentAsync(host, studentProfile.Id, batch.Id);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Cache headers
        Assert.True(response.Headers.CacheControl?.NoStore);

        var rawJson = await response.Content.ReadAsStringAsync();

        // Safe fields MUST be present
        Assert.Contains(enrollment.Id.ToString(), rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(studentProfile.Id.ToString(), rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Safe Display Name", rawJson);

        // Strict privacy: Student email, user ID, phone, password, payment secrets MUST NOT leak
        Assert.DoesNotContain("student-priv@example.test", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(studentUser.Id.ToString(), rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("phoneNumber", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("orderId", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("guardian", rawJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Entitlement_calculation_in_batch_roster()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, teacher, token) = await CreateTeacherWithTokenAsync(host, client, "entitle-teacher@example.test");
        var (_, batch) = await CreateClassAndBatchAsync(host, teacher.Id, "Entitle Class", batchStatus: BatchStatus.Ongoing);

        var (_, s1) = await CreateStudentAsync(host, "s-paid@example.test", "Paid Student");
        var (_, s2) = await CreateStudentAsync(host, "s-unpaid@example.test", "Unpaid Student");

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
                HourlyRate = 1200m,
                CommissionPercentage = 10m,
                IsActive = true
            };
            db.PricingPolicies.Add(policy);

            var paidOrder = new Order
            {
                Id = Guid.NewGuid(),
                StudentId = s1.Id,
                BatchId = batch.Id,
                PricingPolicyId = policy.Id,
                HourlyRateSnapshot = 1200m,
                BillableHoursSnapshot = 2m,
                Amount = 2400m,
                CurrencyCode = "LKR",
                Status = OrderStatus.Paid
            };
            db.Orders.Add(paidOrder);
            paidOrderId = paidOrder.Id;

            var pendingOrder = new Order
            {
                Id = Guid.NewGuid(),
                StudentId = s2.Id,
                BatchId = batch.Id,
                PricingPolicyId = policy.Id,
                HourlyRateSnapshot = 1200m,
                BillableHoursSnapshot = 2m,
                Amount = 2400m,
                CurrencyCode = "LKR",
                Status = OrderStatus.Pending
            };
            db.Orders.Add(pendingOrder);
            pendingOrderId = pendingOrder.Id;

            await db.SaveChangesAsync();
        }

        var ePaid = await CreateEnrollmentAsync(host, s1.Id, batch.Id, EnrollmentStatus.Active,
            accessStartsAt: now.AddDays(-1), accessEndsAt: now.AddDays(30), orderId: paidOrderId);

        var ePending = await CreateEnrollmentAsync(host, s2.Id, batch.Id, EnrollmentStatus.Active,
            accessStartsAt: now.AddDays(-1), accessEndsAt: now.AddDays(30), orderId: pendingOrderId);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync($"/api/v1/teacher/batches/{batch.Id}/students");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = await response.Content.ReadFromJsonAsync<PagedResult<TeacherBatchStudentDto>>();
        Assert.NotNull(data);
        var itemsById = data.Items.ToDictionary(x => x.EnrollmentId);

        Assert.True(itemsById[ePaid.Id].IsAccessActive);
        Assert.False(itemsById[ePending.Id].IsAccessActive);
    }
}
