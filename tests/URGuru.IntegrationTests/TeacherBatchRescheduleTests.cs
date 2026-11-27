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
using URGuru.Api.Persistence;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Notifications.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public class TeacherBatchRescheduleTests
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
        using var scope = host.Services.CreateScope();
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
        BatchStatus batchStatus = BatchStatus.Scheduled,
        DateOnly? startsOn = null,
        DateOnly? endsOn = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var sOn = startsOn ?? new DateOnly(2027, 1, 1);
        var eOn = endsOn ?? new DateOnly(2027, 1, 31);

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
            StartsOn = sOn,
            EndsOn = eOn,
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
            EffectiveFrom = sOn,
            EffectiveTo = eOn
        });
        db.ClassBatches.Add(batch);

        await db.SaveChangesAsync();
        return (offering, batch);
    }

    private static async Task<Enrollment> CreateEnrollmentAsync(
        AuthFlowTests.AuthHost host,
        Guid studentProfileId,
        Guid batchId,
        EnrollmentStatus status = EnrollmentStatus.Active)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var enrollment = new Enrollment
        {
            Id = Guid.NewGuid(),
            StudentId = studentProfileId,
            BatchId = batchId,
            Status = status,
            AccessStartsAtUtc = DateTimeOffset.UtcNow.AddDays(-1),
            AccessEndsAtUtc = DateTimeOffset.UtcNow.AddDays(30),
            EnrolledAtUtc = DateTimeOffset.UtcNow
        };
        db.Enrollments.Add(enrollment);
        await db.SaveChangesAsync();
        return enrollment;
    }

    private static async Task<LiveSession> CreateLiveSessionAsync(
        AuthFlowTests.AuthHost host,
        Guid batchId,
        string title,
        DateTimeOffset scheduledStart,
        DateTimeOffset scheduledEnd,
        LiveSessionStatus status = LiveSessionStatus.Scheduled)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var session = new LiveSession
        {
            Id = Guid.NewGuid(),
            BatchId = batchId,
            Title = title,
            Description = "Live class session",
            ScheduledStartAtUtc = scheduledStart,
            ScheduledEndAtUtc = scheduledEnd,
            Status = status,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.LiveSessions.Add(session);
        await db.SaveChangesAsync();
        return session;
    }

    [Fact]
    public async Task Anonymous_returns_401()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);

        var response = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{Guid.NewGuid()}/reschedule", new
        {
            reason = "Medical emergency",
            startsOn = "2027-02-01",
            endsOn = "2027-02-28"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Non_teacher_returns_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);

        // Student login
        var (studentUser, _) = await CreateStudentAsync(host, "student_tester@urguru.lk");
        var token = await AuthFlowTests.Login(client, "student_tester@urguru.lk", "Valid!Pass123");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var response = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{Guid.NewGuid()}/reschedule", new
        {
            reason = "Teacher sick",
            startsOn = "2027-02-01"
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Suspended_teacher_blocked_with_403()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, _) = await CreateTeacherWithTokenAsync(host, client, "active_teacher@urguru.lk");
        var (_, batch) = await CreateClassAndBatchAsync(host, profile.Id);

        var (suspendedUser, _, suspendedToken) = await CreateTeacherWithTokenAsync(
            host, client, "suspended_teacher@urguru.lk");

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var u = await db.Users.FindAsync(suspendedUser.Id);
            u!.SuspendedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", suspendedToken);

        var response = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "Weather disruption",
            startsOn = "2027-02-01"
        });

        Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Missing_teacher_profile_cannot_reschedule()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);

        // Create teacher user without TeacherProfile record
        using (var scope = host.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "unprofiled_teacher@urguru.lk",
                Email = "unprofiled_teacher@urguru.lk",
                FullName = "Unprofiled Teacher",
                EmailConfirmed = true,
                IsActive = true
            };
            await userManager.CreateAsync(user, "Valid!Pass123");
            await userManager.AddToRoleAsync(user, UserRoles.Teacher);
        }

        var token = await AuthFlowTests.Login(client, "unprofiled_teacher@urguru.lk", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);

        var response = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{Guid.NewGuid()}/reschedule", new
        {
            reason = "Teacher leave",
            startsOn = "2027-02-01"
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Nonexistent_or_foreign_batch_returns_uniform_404()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile1, token1) = await CreateTeacherWithTokenAsync(host, client, "t1@urguru.lk");
        var (_, profile2, _) = await CreateTeacherWithTokenAsync(host, client, "t2@urguru.lk");

        var (_, batch2) = await CreateClassAndBatchAsync(host, profile2.Id, "Teacher 2 Class");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);

        // 1. Nonexistent batch
        var responseNonexistent = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{Guid.NewGuid()}/reschedule", new
        {
            reason = "Shift timetable",
            startsOn = "2027-02-01"
        });
        Assert.Equal(HttpStatusCode.NotFound, responseNonexistent.StatusCode);

        // 2. Foreign batch (belongs to Teacher 2)
        var responseForeign = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch2.Id}/reschedule", new
        {
            reason = "Shift timetable",
            startsOn = "2027-02-01"
        });
        Assert.Equal(HttpStatusCode.NotFound, responseForeign.StatusCode);
    }

    [Fact]
    public async Task Reschedule_archived_class_returns_409()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_archived@urguru.lk");
        var (_, batch) = await CreateClassAndBatchAsync(host, profile.Id, classStatus: ClassStatus.Archived);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "Annual calendar shift",
            startsOn = "2027-02-01"
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Reschedule_completed_or_cancelled_batch_returns_409()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_terminal@urguru.lk");
        var (_, completedBatch) = await CreateClassAndBatchAsync(host, profile.Id, "Class 1", batchStatus: BatchStatus.Completed);
        var (_, cancelledBatch) = await CreateClassAndBatchAsync(host, profile.Id, "Class 2", batchStatus: BatchStatus.Cancelled);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Completed
        var responseCompleted = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{completedBatch.Id}/reschedule", new
        {
            reason = "Completed batch extension",
            startsOn = "2027-02-01"
        });
        Assert.Equal(HttpStatusCode.Conflict, responseCompleted.StatusCode);

        // Cancelled
        var responseCancelled = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{cancelledBatch.Id}/reschedule", new
        {
            reason = "Cancelled batch revival",
            startsOn = "2027-02-01"
        });
        Assert.Equal(HttpStatusCode.Conflict, responseCancelled.StatusCode);
    }

    [Fact]
    public async Task Empty_body_or_missing_reason_or_unknown_props_returns_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_validation@urguru.lk");
        var (_, batch) = await CreateClassAndBatchAsync(host, profile.Id);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Empty body
        var emptyContent = new StringContent("{}", Encoding.UTF8, "application/json");
        var resEmpty = await client.PostAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", emptyContent);
        Assert.Equal(HttpStatusCode.BadRequest, resEmpty.StatusCode);

        // 2. Missing reason
        var resNoReason = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            startsOn = "2027-02-01"
        });
        Assert.Equal(HttpStatusCode.BadRequest, resNoReason.StatusCode);

        // 3. Empty/whitespace reason
        var resBlankReason = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "   ",
            startsOn = "2027-02-01"
        });
        Assert.Equal(HttpStatusCode.BadRequest, resBlankReason.StatusCode);

        // 4. Unknown/forbidden property (e.g., client trying to modify capacity or price)
        var jsonWithUnknown = JsonSerializer.Serialize(new
        {
            reason = "Time conflict",
            startsOn = "2027-02-01",
            capacity = 10
        });
        var resUnknown = await client.PostAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new StringContent(jsonWithUnknown, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, resUnknown.StatusCode);

        // 5. No changes specified (only reason provided)
        var resOnlyReason = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "Exam postponement"
        });
        Assert.Equal(HttpStatusCode.BadRequest, resOnlyReason.StatusCode);
    }

    [Fact]
    public async Task Explicit_null_fields_return_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_nulls@urguru.lk");
        var (_, batch) = await CreateClassAndBatchAsync(host, profile.Id);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var jsonWithNull = "{\"reason\": \"Test reason\", \"schedules\": null}";
        var res = await client.PostAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new StringContent(jsonWithNull, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Invalid_date_ranges_or_schedule_times_returns_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_invalid_times@urguru.lk");
        var (_, batch) = await CreateClassAndBatchAsync(host, profile.Id);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. endsOn before startsOn
        var resInvertedDates = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "Schedule overhaul",
            startsOn = "2027-03-01",
            endsOn = "2027-02-01"
        });
        Assert.Equal(HttpStatusCode.BadRequest, resInvertedDates.StatusCode);

        // 2. Schedule startTime >= endTime
        var resInvertedTimes = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "Schedule overhaul",
            schedules = new[]
            {
                new
                {
                    dayOfWeek = "Tuesday",
                    startTime = "11:00",
                    endTime = "10:00"
                }
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, resInvertedTimes.StatusCode);

        // 3. Schedule effective date out of batch date range
        var resDateOutOfRange = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "Schedule overhaul",
            startsOn = "2027-01-01",
            endsOn = "2027-01-31",
            schedules = new[]
            {
                new
                {
                    dayOfWeek = "Tuesday",
                    startTime = "09:00",
                    endTime = "11:00",
                    effectiveFrom = "2026-12-01"
                }
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, resDateOutOfRange.StatusCode);
    }

    [Fact]
    public async Task Internal_schedule_conflict_returns_400()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_intra_conflict@urguru.lk");
        var (_, batch) = await CreateClassAndBatchAsync(host, profile.Id);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "Double slotting",
            schedules = new[]
            {
                new
                {
                    dayOfWeek = "Wednesday",
                    startTime = "10:00",
                    endTime = "12:00"
                },
                new
                {
                    dayOfWeek = "Wednesday",
                    startTime = "11:00",
                    endTime = "13:00"
                }
            }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Cross_batch_conflict_returns_409_while_self_is_excluded()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_cross_conflict@urguru.lk");
        var (_, batch1) = await CreateClassAndBatchAsync(host, profile.Id, "Batch 1", startsOn: new DateOnly(2027, 2, 1), endsOn: new DateOnly(2027, 2, 28));

        // Create Batch 2 with Thursday 09:00 - 11:00
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var offering2 = new ClassOffering
            {
                Id = Guid.NewGuid(),
                TeacherProfileId = profile.Id,
                Title = "Physics Batch",
                Description = "A/L Physics",
                Grade = 12,
                Medium = "Tamil",
                Status = ClassStatus.Published,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            offering2.ClassSubjects.Add(new ClassSubject { ClassOfferingId = offering2.Id, SubjectId = BiologyId });
            db.ClassOfferings.Add(offering2);

            var batch2 = new ClassBatch
            {
                Id = Guid.NewGuid(),
                ClassOfferingId = offering2.Id,
                BatchName = "Batch 2",
                Capacity = 20,
                Status = BatchStatus.Scheduled,
                StartsOn = new DateOnly(2027, 2, 1),
                EndsOn = new DateOnly(2027, 2, 28),
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            batch2.BatchSchedules.Add(new BatchSchedule
            {
                Id = Guid.NewGuid(),
                BatchId = batch2.Id,
                DayOfWeek = DayOfWeek.Thursday,
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(11, 0),
                TimeZoneId = "Asia/Colombo",
                EffectiveFrom = batch2.StartsOn,
                EffectiveTo = batch2.EndsOn
            });
            db.ClassBatches.Add(batch2);
            await db.SaveChangesAsync();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Try to reschedule Batch 1 to Thursday 10:00 - 12:00 -> Collides with Batch 2 (09:00 - 11:00) -> 409 Conflict
        var resConflict = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch1.Id}/reschedule", new
        {
            reason = "Shift to Thursday",
            schedules = new[]
            {
                new
                {
                    dayOfWeek = "Thursday",
                    startTime = "10:00",
                    endTime = "12:00"
                }
            }
        });
        Assert.Equal(HttpStatusCode.Conflict, resConflict.StatusCode);

        // 2. Rescheduling Batch 1 to Friday 09:00 - 11:00 -> No collision with other batch -> 200 OK
        var resSuccess = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch1.Id}/reschedule", new
        {
            reason = "Shift to Friday instead",
            schedules = new[]
            {
                new
                {
                    dayOfWeek = "Friday",
                    startTime = "09:00",
                    endTime = "11:00"
                }
            }
        });
        Assert.Equal(HttpStatusCode.OK, resSuccess.StatusCode);
    }

    [Fact]
    public async Task Valid_reschedule_preserves_past_and_completed_sessions_and_cancels_future_scheduled_sessions()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_sessions@urguru.lk");
        var (_, batch) = await CreateClassAndBatchAsync(host, profile.Id);

        // 1 past session (completed)
        var pastSession = await CreateLiveSessionAsync(
            host,
            batch.Id,
            "Session 1 (Past)",
            DateTimeOffset.UtcNow.AddDays(-7),
            DateTimeOffset.UtcNow.AddDays(-7).AddHours(2),
            LiveSessionStatus.Completed);

        // 1 future session (scheduled)
        var futureSession = await CreateLiveSessionAsync(
            host,
            batch.Id,
            "Session 2 (Future)",
            DateTimeOffset.UtcNow.AddDays(7),
            DateTimeOffset.UtcNow.AddDays(7).AddHours(2),
            LiveSessionStatus.Scheduled);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var reasonText = "National election date change";
        var response = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = reasonText,
            endsOn = "2027-02-28"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<RescheduleBatchResponse>();
        Assert.NotNull(result);
        Assert.Equal(1, result.AffectedFutureSessionsCount);

        // Verify DB session states
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var pastDb = await db.LiveSessions.FindAsync(pastSession.Id);
        Assert.NotNull(pastDb);
        Assert.Equal(LiveSessionStatus.Completed, pastDb.Status);
        Assert.Null(pastDb.CancelledAtUtc);

        var futureDb = await db.LiveSessions.FindAsync(futureSession.Id);
        Assert.NotNull(futureDb);
        Assert.Equal(LiveSessionStatus.Cancelled, futureDb.Status);
        Assert.NotNull(futureDb.CancelledAtUtc);
        Assert.Equal($"Batch rescheduled: {reasonText}", futureDb.CancellationReason);
    }

    [Fact]
    public async Task Durable_notifications_and_audit_log_created_atomically()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (teacherUser, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_notify@urguru.lk");
        var (_, batch) = await CreateClassAndBatchAsync(host, profile.Id);

        // Enrolled students: Active, Pending, and Cancelled
        var (s1User, s1Profile) = await CreateStudentAsync(host, "active_student@urguru.lk", "Active Student");
        var (s2User, s2Profile) = await CreateStudentAsync(host, "pending_student@urguru.lk", "Pending Student");
        var (s3User, s3Profile) = await CreateStudentAsync(host, "cancelled_student@urguru.lk", "Cancelled Student");

        await CreateEnrollmentAsync(host, s1Profile.Id, batch.Id, EnrollmentStatus.Active);
        await CreateEnrollmentAsync(host, s2Profile.Id, batch.Id, EnrollmentStatus.Pending);
        await CreateEnrollmentAsync(host, s3Profile.Id, batch.Id, EnrollmentStatus.Cancelled);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var reasonText = "Curriculum reform alignment";
        var response = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = reasonText,
            schedules = new[]
            {
                new
                {
                    dayOfWeek = "Tuesday",
                    startTime = "14:00",
                    endTime = "16:00"
                }
            }
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<RescheduleBatchResponse>();
        Assert.NotNull(result);
        Assert.Equal(2, result.NotifiedStudentCount); // Active and Pending only

        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        // Verify notifications in DB
        var notifications = await db.Notifications.Where(n => n.RelatedEntityId == batch.Id).ToListAsync();
        Assert.Equal(2, notifications.Count);
        Assert.Contains(notifications, n => n.UserId == s1User.Id && n.Type == "BatchRescheduled" && n.Message.Contains(reasonText));
        Assert.Contains(notifications, n => n.UserId == s2User.Id && n.Type == "BatchRescheduled" && n.Message.Contains(reasonText));
        Assert.DoesNotContain(notifications, n => n.UserId == s3User.Id);

        // Verify audit log in DB
        var audit = await db.AuditLogs.FirstOrDefaultAsync(a => a.EntityId == batch.Id.ToString() && a.ActionType == "BatchRescheduled");
        Assert.NotNull(audit);
        Assert.Equal(teacherUser.Id, audit.ActorUserId);
        Assert.Contains(reasonText, audit.Description);
        Assert.NotNull(audit.BeforeData);
        Assert.NotNull(audit.AfterData);
    }

    [Fact]
    public async Task Teaching_hours_delta_and_financial_reconciliation_status()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_reconciliation@urguru.lk");

        // Starts 2027-02-01 (Monday) to 2027-02-28 (Sunday). Exactly 4 weeks (4 Mondays).
        // 1 schedule: Monday 08:00 - 10:00 (2 hrs) = 8 hrs total.
        var (_, batch) = await CreateClassAndBatchAsync(
            host, profile.Id, "4-Week Class",
            startsOn: new DateOnly(2027, 2, 1),
            endsOn: new DateOnly(2027, 2, 28));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Reschedule to Tuesday 08:00 - 10:00 (2 hrs, exactly 4 Tuesdays in Feb 2027: 2nd, 9th, 16th, 23rd).
        // Total hours remain 8 hrs -> Delta = 0 -> "NoFinancialImpact"
        var res1 = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "Move Monday to Tuesday",
            schedules = new[]
            {
                new
                {
                    dayOfWeek = "Tuesday",
                    startTime = "08:00",
                    endTime = "10:00"
                }
            }
        });

        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        var res1Dto = await res1.Content.ReadFromJsonAsync<RescheduleBatchResponse>();
        Assert.NotNull(res1Dto);
        Assert.Equal(8.0m, res1Dto.PreviousTeachingHours);
        Assert.Equal(8.0m, res1Dto.NewTeachingHours);
        Assert.Equal(0.0m, res1Dto.HoursDelta);
        Assert.Equal("NoFinancialImpact", res1Dto.FinancialReconciliationStatus);

        // 2. Reschedule to add a second schedule (Thursday 08:00 - 10:00: 4 Thursdays).
        // New total hours: 16 hrs -> Delta = +8 hrs -> "PolicyUnresolvedPendingAdminReview"
        var res2 = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "Double weekly hours",
            schedules = new[]
            {
                new
                {
                    dayOfWeek = "Tuesday",
                    startTime = "08:00",
                    endTime = "10:00"
                },
                new
                {
                    dayOfWeek = "Thursday",
                    startTime = "08:00",
                    endTime = "10:00"
                }
            }
        });

        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        var res2Dto = await res2.Content.ReadFromJsonAsync<RescheduleBatchResponse>();
        Assert.NotNull(res2Dto);
        Assert.Equal(8.0m, res2Dto.PreviousTeachingHours);
        Assert.Equal(16.0m, res2Dto.NewTeachingHours);
        Assert.Equal(8.0m, res2Dto.HoursDelta);
        Assert.Equal("PolicyUnresolvedPendingAdminReview", res2Dto.FinancialReconciliationStatus);
    }

    [Fact]
    public async Task Safe_identical_retry_is_idempotent()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_idempotent@urguru.lk");
        var (_, batch) = await CreateClassAndBatchAsync(host, profile.Id);

        var (sUser, sProfile) = await CreateStudentAsync(host, "idem_student@urguru.lk");
        await CreateEnrollmentAsync(host, sProfile.Id, batch.Id, EnrollmentStatus.Active);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new
        {
            reason = "Idempotent schedule shift",
            schedules = new[]
            {
                new
                {
                    dayOfWeek = "Friday",
                    startTime = "15:00",
                    endTime = "17:00"
                }
            }
        };

        // First call: mutates DB, sends 1 notification, logs audit
        var firstResponse = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", payload);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var firstDto = await firstResponse.Content.ReadFromJsonAsync<RescheduleBatchResponse>();
        Assert.NotNull(firstDto);
        Assert.Equal(1, firstDto.NotifiedStudentCount);

        // Count DB records
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var notifCountFirst = await db.Notifications.CountAsync(n => n.RelatedEntityId == batch.Id);
        var auditCountFirst = await db.AuditLogs.CountAsync(a => a.EntityId == batch.Id.ToString() && a.ActionType == "BatchRescheduled");

        Assert.Equal(1, notifCountFirst);
        Assert.Equal(1, auditCountFirst);

        // Second call with IDENTICAL payload: should succeed idempotently without creating duplicate notifications or audit entries
        var secondResponse = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", payload);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var secondDto = await secondResponse.Content.ReadFromJsonAsync<RescheduleBatchResponse>();
        Assert.NotNull(secondDto);
        Assert.Equal(0, secondDto.NotifiedStudentCount);
        Assert.Equal(0, secondDto.AffectedFutureSessionsCount);
        Assert.Equal(0.0m, secondDto.HoursDelta);
        Assert.Equal("NoFinancialImpact", secondDto.FinancialReconciliationStatus);

        // Verify DB counts did not increase
        var notifCountSecond = await db.Notifications.CountAsync(n => n.RelatedEntityId == batch.Id);
        var auditCountSecond = await db.AuditLogs.CountAsync(a => a.EntityId == batch.Id.ToString() && a.ActionType == "BatchRescheduled");

        Assert.Equal(notifCountFirst, notifCountSecond);
        Assert.Equal(auditCountFirst, auditCountSecond);
    }

    [Fact]
    public async Task Cache_headers_present()
    {
        using var host = new AuthFlowTests.AuthHost();
        var client = CreateClient(host);
        await SeedCatalogAsync(host);

        var (_, profile, token) = await CreateTeacherWithTokenAsync(host, client, "t_cache@urguru.lk");
        var (_, batch) = await CreateClassAndBatchAsync(host, profile.Id);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsJsonAsync($"/api/v1/teacher/batches/{batch.Id}/reschedule", new
        {
            reason = "Header check test",
            endsOn = "2027-02-28"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Contains(response.Headers.Pragma, p => p.Name == "no-cache");
    }
}
