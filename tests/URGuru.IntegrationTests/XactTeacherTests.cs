using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Persistence;
using URGuru.Api.Xact;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class XactTeacherTests
{
    private static readonly Guid BioStreamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid BiologyId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid ChemistryId = Guid.Parse("66666666-6666-6666-6666-666666666662");

    private static HttpClient CreateClient(AuthFlowTests.AuthHost host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task<(ApplicationUser User, TeacherProfile Profile, string Token)> CreateTeacherAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        string email,
        VerificationStatus status = VerificationStatus.Approved,
        Guid[]? authorizedSubjectIds = null)
    {
        const string password = "Valid!Teacher123";
        using var scope = host.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = "Teacher " + email.Split('@')[0],
            EmailConfirmed = true,
            IsActive = true
        };
        var created = await userManager.CreateAsync(user, password);
        Assert.True(created.Succeeded, string.Join(",", created.Errors));
        await userManager.AddToRoleAsync(user, UserRoles.Teacher);

        var profile = new TeacherProfile
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Headline = "A/L Senior Lecturer",
            Bio = "Experienced A/L teacher",
            NicNumber = "1985" + Guid.NewGuid().ToString("N")[..8],
            VerificationStatus = status,
            VerifiedAtUtc = status == VerificationStatus.Approved ? DateTimeOffset.UtcNow : null
        };
        db.TeacherProfiles.Add(profile);

        if (authorizedSubjectIds is { Length: > 0 })
        {
            foreach (var subId in authorizedSubjectIds)
            {
                db.TeacherApplicationSubjects.Add(new TeacherApplicationSubject
                {
                    TeacherProfileId = profile.Id,
                    SubjectId = subId
                });
            }
        }

        await db.SaveChangesAsync();
        var token = await AuthFlowTests.Login(client, email, password);
        return (user, profile, token.AccessToken);
    }

    private static async Task<(ApplicationUser User, StudentProfile Profile, string Token)> CreateStudentAsync(
        AuthFlowTests.AuthHost host,
        HttpClient client,
        string email,
        string fullName)
    {
        const string password = "Valid!Pass123";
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
        var created = await userManager.CreateAsync(user, password);
        Assert.True(created.Succeeded, string.Join(",", created.Errors));
        await userManager.AddToRoleAsync(user, UserRoles.Student);

        var profile = new StudentProfile
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Grade = 12,
            Medium = "Tamil",
            StreamId = BioStreamId
        };
        db.StudentProfiles.Add(profile);
        await db.SaveChangesAsync();

        var token = await AuthFlowTests.Login(client, email, password);
        return (user, profile, token.AccessToken);
    }

    private static async Task<(ClassOffering ClassOffering, ClassBatch Batch)> CreateClassBatchAsync(
        AuthFlowTests.AuthHost host,
        Guid teacherProfileId,
        Guid subjectId,
        ClassStatus classStatus = ClassStatus.Published,
        BatchStatus batchStatus = BatchStatus.Ongoing)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var offering = new ClassOffering
        {
            Id = Guid.NewGuid(),
            TeacherProfileId = teacherProfileId,
            Title = "A/L Biology 2026",
            Description = "Biology Theory and Revision",
            Grade = 12,
            Medium = "Tamil",
            Status = classStatus
        };
        offering.ClassSubjects.Add(new ClassSubject { ClassOfferingId = offering.Id, SubjectId = subjectId });

        var batch = new ClassBatch
        {
            Id = Guid.NewGuid(),
            ClassOfferingId = offering.Id,
            BatchName = "Batch A",
            Capacity = 20,
            Status = batchStatus,
            StartsOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-10)),
            EndsOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(90))
        };

        db.ClassOfferings.Add(offering);
        db.ClassBatches.Add(batch);
        await db.SaveChangesAsync();
        return (offering, batch);
    }

    private static async Task EnrollStudentAsync(
        AuthFlowTests.AuthHost host,
        Guid batchId,
        Guid studentProfileId,
        EnrollmentStatus status = EnrollmentStatus.Active,
        DateTimeOffset? accessStartsAtUtc = null,
        DateTimeOffset? accessEndsAtUtc = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
        var now = host.Clock.GetUtcNow();

        db.Enrollments.Add(new Enrollment
        {
            Id = Guid.NewGuid(),
            BatchId = batchId,
            StudentId = studentProfileId,
            Status = status,
            AccessStartsAtUtc = accessStartsAtUtc ?? now.AddDays(-5),
            AccessEndsAtUtc = accessEndsAtUtc ?? now.AddDays(30)
        });
        await db.SaveChangesAsync();
    }

    private static HttpRequestMessage AuthGet(string url, string token)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return req;
    }

    private static HttpRequestMessage AuthPost<T>(string url, string token, T body)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return req;
    }

    [Fact]
    public async Task Teacher_paper_end_to_end_flow_and_results_visibility()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, teacher, teacherToken) = await CreateTeacherAsync(host, client, "xact-t1@example.test", authorizedSubjectIds: [BiologyId]);
        var (_, student1, student1Token) = await CreateStudentAsync(host, client, "xact-s1@example.test", "Aarav Perera");
        var (_, student2, student2Token) = await CreateStudentAsync(host, client, "xact-s2@example.test", "Bala Silva");
        var (_, unassignedStudent, unassignedToken) = await CreateStudentAsync(host, client, "xact-s3@example.test", "Chitra Fernando");

        var (_, batch) = await CreateClassBatchAsync(host, teacher.Id, BiologyId);
        await EnrollStudentAsync(host, batch.Id, student1.Id);
        await EnrollStudentAsync(host, batch.Id, student2.Id);

        // 1. MVP-11-001: Create teacher MCQ paper
        var createReq = new CreateTeacherPaperRequest(
            Title: "Unit 1 Cell Biology Assessment",
            SubjectId: BiologyId,
            Medium: "Tamil",
            DurationMinutes: 45,
            Questions:
            [
                new CreateTeacherPaperQuestionItem("EM-Q-TOPIC-BIO-01-001"),
                new CreateTeacherPaperQuestionItem("EM-Q-TOPIC-BIO-01-002"),
                new CreateTeacherPaperQuestionItem("EM-Q-TOPIC-BIO-01-003")
            ],
            Publish: true);

        var createRes = await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", teacherToken, createReq));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        Assert.Equal("no-store", createRes.Headers.CacheControl?.ToString());

        var createJson = await createRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain("correctOption", createJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("explanation", createJson, StringComparison.OrdinalIgnoreCase);

        var createdPaper = JsonSerializer.Deserialize<TeacherPaperDetailResponse>(createJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(createdPaper);
        Assert.Equal("Unit 1 Cell Biology Assessment", createdPaper.Title);
        Assert.Equal("Published", createdPaper.Status);
        Assert.Equal(3, createdPaper.QuestionCount);
        Assert.Equal(3, createdPaper.Questions.Count);
        Assert.Equal(1, createdPaper.Questions[0].Position);
        Assert.Equal("EM-Q-TOPIC-BIO-01-001", createdPaper.Questions[0].ExternalQuestionId);

        // 2. MVP-11-002: List teacher papers
        var listRes = await client.SendAsync(AuthGet("/api/v1/xact/teacher/papers?page=1&pageSize=10", teacherToken));
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        var list = await listRes.Content.ReadFromJsonAsync<XactPagedResult<TeacherPaperSummaryResponse>>();
        Assert.NotNull(list);
        Assert.Equal(1, list.TotalCount);
        Assert.Single(list.Items);
        Assert.Equal(createdPaper.PaperId, list.Items[0].PaperId);
        Assert.Equal(0, list.Items[0].AssignmentCount);

        // 3. MVP-11-003: View teacher paper detail
        var detailRes = await client.SendAsync(AuthGet($"/api/v1/xact/teacher/papers/{createdPaper.PaperId}", teacherToken));
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        var detailJson = await detailRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain("correctOption", detailJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("explanation", detailJson, StringComparison.OrdinalIgnoreCase);
        var detail = JsonSerializer.Deserialize<TeacherPaperDetailResponse>(detailJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(detail);
        Assert.Equal(3, detail.Questions.Count);
        Assert.Equal("EM-Q-TOPIC-BIO-01-003", detail.Questions[2].ExternalQuestionId);

        // 4. MVP-11-004: Assign paper to enrolled batch students
        var now = host.Clock.GetUtcNow();
        var dueAt = now.AddDays(5);
        var assignRes = await client.SendAsync(AuthPost(
            $"/api/v1/xact/teacher/papers/{createdPaper.PaperId}/assign",
            teacherToken,
            new AssignTeacherPaperRequest(BatchId: batch.Id, StudentIds: null, DueAtUtc: dueAt)));
        Assert.Equal(HttpStatusCode.Created, assignRes.StatusCode);
        var assignment = await assignRes.Content.ReadFromJsonAsync<TeacherAssignmentResponse>();
        Assert.NotNull(assignment);
        Assert.Equal(createdPaper.PaperId, assignment.PaperId);
        Assert.Equal(batch.Id, assignment.BatchId);
        Assert.Equal(2, assignment.RecipientCount);
        Assert.Contains(student1.Id, assignment.RecipientStudentIds);
        Assert.Contains(student2.Id, assignment.RecipientStudentIds);

        // 5. MVP-11-005: Assigned students see their assignment; unassigned student sees none
        var s1AssignmentsRes = await client.SendAsync(AuthGet("/api/v1/xact/me/assignments", student1Token));
        Assert.Equal(HttpStatusCode.OK, s1AssignmentsRes.StatusCode);
        var s1Json = await s1AssignmentsRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain("correctOption", s1Json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("explanation", s1Json, StringComparison.OrdinalIgnoreCase);
        var s1Assignments = JsonSerializer.Deserialize<XactPagedResult<StudentAssignmentResponse>>(s1Json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(s1Assignments);
        Assert.Single(s1Assignments.Items);
        Assert.Equal(assignment.AssignmentId, s1Assignments.Items[0].AssignmentId);
        Assert.Equal(createdPaper.PaperId, s1Assignments.Items[0].PaperId);
        Assert.Equal("NotStarted", s1Assignments.Items[0].AttemptStatus);
        Assert.Null(s1Assignments.Items[0].Score);

        var unassignedRes = await client.SendAsync(AuthGet("/api/v1/xact/me/assignments", unassignedToken));
        Assert.Equal(HttpStatusCode.OK, unassignedRes.StatusCode);
        var unassignedList = await unassignedRes.Content.ReadFromJsonAsync<XactPagedResult<StudentAssignmentResponse>>();
        Assert.NotNull(unassignedList);
        Assert.Empty(unassignedList.Items);

        // Seed existing attempts/scores (simulating Module 10 attempt/scoring data)
        // Also seed an attempt for unassignedStudent to verify teacher NEVER sees unassigned students!
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var submittedAttempt = new XactAttempt
            {
                Id = Guid.NewGuid(),
                ExamId = createdPaper.PaperId,
                StudentId = student1.Id,
                StartedAtUtc = now.AddMinutes(5),
                DeadlineAtUtc = now.AddMinutes(50),
                SubmittedAtUtc = now.AddMinutes(20),
                Status = XactAttemptStatus.Submitted,
                Score = 66.67m,
                CorrectCount = 2,
                IncorrectCount = 1,
                UnansweredCount = 0
            };
            var inProgressAttempt = new XactAttempt
            {
                Id = Guid.NewGuid(),
                ExamId = createdPaper.PaperId,
                StudentId = student2.Id,
                StartedAtUtc = now.AddMinutes(1),
                DeadlineAtUtc = now.AddMinutes(46),
                Status = XactAttemptStatus.InProgress,
                Score = 33.33m, // Pre-submit score must NOT be surfaced while InProgress
                CorrectCount = 1,
                IncorrectCount = 0,
                UnansweredCount = 2
            };
            var unassignedAttempt = new XactAttempt
            {
                Id = Guid.NewGuid(),
                ExamId = createdPaper.PaperId,
                StudentId = unassignedStudent.Id,
                StartedAtUtc = now.AddMinutes(2),
                DeadlineAtUtc = now.AddMinutes(47),
                SubmittedAtUtc = now.AddMinutes(15),
                Status = XactAttemptStatus.Submitted,
                Score = 100.00m,
                CorrectCount = 3,
                IncorrectCount = 0,
                UnansweredCount = 0
            };
            db.XactAttempts.AddRange(submittedAttempt, inProgressAttempt, unassignedAttempt);

            var recipient1 = await db.XactAssignmentStudents.SingleAsync(s =>
                s.AssignmentId == assignment.AssignmentId && s.StudentId == student1.Id);
            recipient1.AttemptId = submittedAttempt.Id;
            recipient1.CompletedAtUtc = submittedAttempt.SubmittedAtUtc;

            await db.SaveChangesAsync();
        }

        // 6. MVP-11-006: Teacher views assignment results
        var resultsRes = await client.SendAsync(AuthGet($"/api/v1/xact/teacher/assignments/{assignment.AssignmentId}/results", teacherToken));
        Assert.Equal(HttpStatusCode.OK, resultsRes.StatusCode);
        var results = await resultsRes.Content.ReadFromJsonAsync<TeacherAssignmentResultsResponse>();
        Assert.NotNull(results);
        Assert.Equal(assignment.AssignmentId, results.AssignmentId);
        Assert.Equal(2, results.TotalAssigned);
        Assert.Equal(1, results.CompletedCount);
        Assert.Equal(1, results.InProgressCount);
        Assert.Equal(0, results.NotStartedCount);
        Assert.Equal(66.67m, results.AverageScore);
        Assert.Equal(2, results.Students.Count);
        Assert.DoesNotContain(results.Students, s => s.StudentId == unassignedStudent.Id);

        var s1Result = Assert.Single(results.Students, s => s.StudentId == student1.Id);
        Assert.Equal("Submitted", s1Result.AttemptStatus);
        Assert.Equal(66.67m, s1Result.Score);
        Assert.Equal(2, s1Result.CorrectCount);
        Assert.Equal(1, s1Result.IncorrectCount);
        Assert.Equal(0, s1Result.UnansweredCount);

        var s2Result = Assert.Single(results.Students, s => s.StudentId == student2.Id);
        Assert.Equal("InProgress", s2Result.AttemptStatus);
        Assert.Null(s2Result.Score); // Not finalized yet

        // Student 1 now sees their completed score on /me/assignments, while Student 2 does not see pre-submit score
        var s1AfterRes = await client.SendAsync(AuthGet("/api/v1/xact/me/assignments?completed=true", student1Token));
        Assert.Equal(HttpStatusCode.OK, s1AfterRes.StatusCode);
        var s1After = await s1AfterRes.Content.ReadFromJsonAsync<XactPagedResult<StudentAssignmentResponse>>();
        Assert.NotNull(s1After);
        Assert.Single(s1After.Items);
        Assert.Equal(66.67m, s1After.Items[0].Score);

        var s2AfterRes = await client.SendAsync(AuthGet("/api/v1/xact/me/assignments", student2Token));
        var s2After = await s2AfterRes.Content.ReadFromJsonAsync<XactPagedResult<StudentAssignmentResponse>>();
        Assert.NotNull(s2After);
        Assert.Single(s2After.Items);
        Assert.Equal("InProgress", s2After.Items[0].AttemptStatus);
        Assert.Null(s2After.Items[0].Score);
    }

    [Fact]
    public async Task Authorization_enforces_roles_and_approved_teacher_status()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var dummyId = Guid.NewGuid();
        var validPaperReq = new CreateTeacherPaperRequest(
            "Auth Paper", BiologyId, "Tamil", 30,
            [new CreateTeacherPaperQuestionItem("EM-Q-AUTH-001")]);

        // Unauthenticated -> 401 on all 6 routes
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/xact/teacher/papers", validPaperReq)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/xact/teacher/papers")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/xact/teacher/papers/{dummyId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync($"/api/v1/xact/teacher/papers/{dummyId}/assign", new AssignTeacherPaperRequest(null, [dummyId], null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/xact/me/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/xact/teacher/assignments/{dummyId}/results")).StatusCode);

        // Student -> 403 on teacher routes
        var (_, _, studentToken) = await CreateStudentAsync(host, client, "role-student@example.test", "Role Student");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", studentToken, validPaperReq))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(AuthGet("/api/v1/xact/teacher/papers", studentToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(AuthGet($"/api/v1/xact/teacher/papers/{dummyId}", studentToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{dummyId}/assign", studentToken, new AssignTeacherPaperRequest(null, [dummyId], null)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(AuthGet($"/api/v1/xact/teacher/assignments/{dummyId}/results", studentToken))).StatusCode);

        // Pending (unapproved) teacher -> 403 on teacher routes
        var (_, _, pendingTeacherToken) = await CreateTeacherAsync(host, client, "pending-t@example.test", VerificationStatus.Pending);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", pendingTeacherToken, validPaperReq))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(AuthGet("/api/v1/xact/teacher/papers", pendingTeacherToken))).StatusCode);

        // Approved teacher -> 403 on student-only /me/assignments
        var (_, _, approvedTeacherToken) = await CreateTeacherAsync(host, client, "approved-t@example.test", VerificationStatus.Approved);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(AuthGet("/api/v1/xact/me/assignments", approvedTeacherToken))).StatusCode);
    }

    [Fact]
    public async Task Cross_teacher_ownership_and_subject_scope_are_strictly_isolated()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, teacherA, tokenA) = await CreateTeacherAsync(host, client, "owner-a@example.test", authorizedSubjectIds: [BiologyId]);
        var (_, teacherB, tokenB) = await CreateTeacherAsync(host, client, "owner-b@example.test", authorizedSubjectIds: [BiologyId]);
        var (_, studentA, _) = await CreateStudentAsync(host, client, "student-a@example.test", "Student A");
        var (_, studentB, _) = await CreateStudentAsync(host, client, "student-b@example.test", "Student B");

        var (_, batchA) = await CreateClassBatchAsync(host, teacherA.Id, BiologyId);
        var (_, batchB) = await CreateClassBatchAsync(host, teacherB.Id, BiologyId);
        await EnrollStudentAsync(host, batchA.Id, studentA.Id);
        await EnrollStudentAsync(host, batchB.Id, studentB.Id);

        // Unauthorized subject (Teacher A is only authorized for Biology, not Chemistry) -> 403
        var wrongSubjectRes = await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", tokenA,
            new CreateTeacherPaperRequest("Chem Paper", ChemistryId, "English", 30, [new CreateTeacherPaperQuestionItem("EM-Q-CHEM-001")])));
        Assert.Equal(HttpStatusCode.Forbidden, wrongSubjectRes.StatusCode);

        // Teacher A creates a Biology paper and assigns to Student A
        var createRes = await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", tokenA,
            new CreateTeacherPaperRequest("Bio Paper A", BiologyId, "Tamil", 30, [new CreateTeacherPaperQuestionItem("EM-Q-BIO-001")])));
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var paperA = await createRes.Content.ReadFromJsonAsync<TeacherPaperDetailResponse>();
        Assert.NotNull(paperA);

        var assignRes = await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{paperA.PaperId}/assign", tokenA,
            new AssignTeacherPaperRequest(batchA.Id, [studentA.Id], host.Clock.GetUtcNow().AddDays(3))));
        Assert.Equal(HttpStatusCode.Created, assignRes.StatusCode);
        var assignmentA = await assignRes.Content.ReadFromJsonAsync<TeacherAssignmentResponse>();
        Assert.NotNull(assignmentA);

        // Teacher B cannot list, view, assign, or read results of Teacher A's paper/assignment (uniform 404)
        var listB = await (await client.SendAsync(AuthGet("/api/v1/xact/teacher/papers", tokenB)))
            .Content.ReadFromJsonAsync<XactPagedResult<TeacherPaperSummaryResponse>>();
        Assert.NotNull(listB);
        Assert.Empty(listB.Items);

        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(AuthGet($"/api/v1/xact/teacher/papers/{paperA.PaperId}", tokenB))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{paperA.PaperId}/assign", tokenB,
            new AssignTeacherPaperRequest(batchB.Id, [studentB.Id], null)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(AuthGet($"/api/v1/xact/teacher/assignments/{assignmentA.AssignmentId}/results", tokenB))).StatusCode);

        // Teacher A cannot assign to Teacher B's batch (404) or Teacher B's student (400)
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{paperA.PaperId}/assign", tokenA,
            new AssignTeacherPaperRequest(batchB.Id, null, null)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{paperA.PaperId}/assign", tokenA,
            new AssignTeacherPaperRequest(null, [studentB.Id], null)))).StatusCode);
    }

    [Fact]
    public async Task Invalid_questions_reference_only_policy_invalid_recipients_and_duplicates_are_rejected()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var (_, teacher, token) = await CreateTeacherAsync(host, client, "val-t@example.test");
        var (_, activeStudent, _) = await CreateStudentAsync(host, client, "val-s-active@example.test", "Active Student");
        var (_, expiredStudent, _) = await CreateStudentAsync(host, client, "val-s-expired@example.test", "Expired Student");
        var (_, refundedStudent, _) = await CreateStudentAsync(host, client, "val-s-refunded@example.test", "Refunded Student");
        var (_, unenrolledStudent, _) = await CreateStudentAsync(host, client, "val-s-none@example.test", "Unenrolled Student");

        var now = host.Clock.GetUtcNow();
        var (_, batch) = await CreateClassBatchAsync(host, teacher.Id, BiologyId);
        await EnrollStudentAsync(host, batch.Id, activeStudent.Id, EnrollmentStatus.Active);
        await EnrollStudentAsync(host, batch.Id, expiredStudent.Id, EnrollmentStatus.Active,
            now.AddDays(-30), now.AddDays(-1));
        await EnrollStudentAsync(host, batch.Id, refundedStudent.Id, EnrollmentStatus.Refunded);

        // Empty question list -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", token,
            new CreateTeacherPaperRequest("Empty", BiologyId, "Tamil", 30, [])))).StatusCode);

        // Invalid external question ID characters -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", token,
            new CreateTeacherPaperRequest("Bad ID", BiologyId, "Tamil", 30, [new CreateTeacherPaperQuestionItem("BAD ID WITH SPACES; DROP")])))).StatusCode);

        // Duplicate external question ID in same paper -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", token,
            new CreateTeacherPaperRequest("Dup Q", BiologyId, "Tamil", 30,
            [
                new CreateTeacherPaperQuestionItem("EM-Q-DUP-001"),
                new CreateTeacherPaperQuestionItem("EM-Q-DUP-001")
            ])))).StatusCode);

        // Unknown provider -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", token,
            new CreateTeacherPaperRequest("Bad Prov", BiologyId, "Tamil", 30,
            [new CreateTeacherPaperQuestionItem("EM-Q-001", ProviderCode: "UNKNOWN_PROVIDER")])))).StatusCode);

        // ReferenceOnly caching policy violation (snapshot reference disallowed) -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", token,
            new CreateTeacherPaperRequest("Snap Viol", BiologyId, "Tamil", 30,
            [new CreateTeacherPaperQuestionItem("EM-Q-001", PermittedSnapshotReference: "cached-content-blob")])))).StatusCode);

        // Draft paper cannot be assigned -> 409
        var draftPaper = await (await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", token,
            new CreateTeacherPaperRequest("Draft Paper", BiologyId, "Tamil", 30, [new CreateTeacherPaperQuestionItem("EM-Q-DRAFT-001")], Publish: false))))
            .Content.ReadFromJsonAsync<TeacherPaperDetailResponse>();
        Assert.NotNull(draftPaper);
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{draftPaper.PaperId}/assign", token,
            new AssignTeacherPaperRequest(batch.Id, [activeStudent.Id], null)))).StatusCode);

        // Published paper for assignment validation tests
        var pubPaper = await (await client.SendAsync(AuthPost("/api/v1/xact/teacher/papers", token,
            new CreateTeacherPaperRequest("Pub Paper", BiologyId, "Tamil", 30, [new CreateTeacherPaperQuestionItem("EM-Q-PUB-001")], Publish: true))))
            .Content.ReadFromJsonAsync<TeacherPaperDetailResponse>();
        Assert.NotNull(pubPaper);

        // Past due date -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{pubPaper.PaperId}/assign", token,
            new AssignTeacherPaperRequest(batch.Id, [activeStudent.Id], now.AddMinutes(-5))))).StatusCode);

        // Duplicate studentIds in payload -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{pubPaper.PaperId}/assign", token,
            new AssignTeacherPaperRequest(batch.Id, [activeStudent.Id, activeStudent.Id], null)))).StatusCode);

        // Ineligible recipients (expired, refunded, unenrolled, nonexistent) -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{pubPaper.PaperId}/assign", token,
            new AssignTeacherPaperRequest(batch.Id, [expiredStudent.Id], null)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{pubPaper.PaperId}/assign", token,
            new AssignTeacherPaperRequest(batch.Id, [refundedStudent.Id], null)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{pubPaper.PaperId}/assign", token,
            new AssignTeacherPaperRequest(null, [unenrolledStudent.Id], null)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{pubPaper.PaperId}/assign", token,
            new AssignTeacherPaperRequest(null, [Guid.NewGuid()], null)))).StatusCode);

        // Valid assignment -> 201
        var firstAssignRes = await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{pubPaper.PaperId}/assign", token,
            new AssignTeacherPaperRequest(batch.Id, [activeStudent.Id], now.AddDays(2))));
        Assert.Equal(HttpStatusCode.Created, firstAssignRes.StatusCode);
        var firstAssign = await firstAssignRes.Content.ReadFromJsonAsync<TeacherAssignmentResponse>();
        Assert.NotNull(firstAssign);

        // Repeated active assignment for same paper & student -> 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{pubPaper.PaperId}/assign", token,
            new AssignTeacherPaperRequest(batch.Id, [activeStudent.Id], now.AddDays(4))))).StatusCode);

        // After closing the first assignment, reusing the same paper creates a fresh assignment without altering prior assignment
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var existing = await db.XactAssignments.SingleAsync(a => a.Id == firstAssign.AssignmentId);
            existing.Status = XactAssignmentStatus.Closed;
            await db.SaveChangesAsync();
        }

        var reuseAssignRes = await client.SendAsync(AuthPost($"/api/v1/xact/teacher/papers/{pubPaper.PaperId}/assign", token,
            new AssignTeacherPaperRequest(batch.Id, [activeStudent.Id], now.AddDays(7))));
        Assert.Equal(HttpStatusCode.Created, reuseAssignRes.StatusCode);
        var reuseAssign = await reuseAssignRes.Content.ReadFromJsonAsync<TeacherAssignmentResponse>();
        Assert.NotNull(reuseAssign);
        Assert.NotEqual(firstAssign.AssignmentId, reuseAssign.AssignmentId);
    }

    [Fact]
    public async Task OpenApi_declares_all_six_xact_teacher_routes_with_bearer_security()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = CreateClient(host);

        var openApi = await client.GetStringAsync("/openapi/v1.json");
        using var doc = JsonDocument.Parse(openApi);
        var paths = doc.RootElement.GetProperty("paths");

        string[] expectedRoutes =
        [
            "/api/v1/xact/teacher/papers",
            "/api/v1/xact/teacher/papers/{paperId}",
            "/api/v1/xact/teacher/papers/{paperId}/assign",
            "/api/v1/xact/me/assignments",
            "/api/v1/xact/teacher/assignments/{assignmentId}/results"
        ];

        foreach (var route in expectedRoutes)
        {
            Assert.True(paths.TryGetProperty(route, out var routeElement), $"Missing OpenAPI route: {route}");
            foreach (var op in routeElement.EnumerateObject())
            {
                Assert.True(op.Value.TryGetProperty("security", out var sec) && sec.GetArrayLength() > 0,
                    $"Route {route} ({op.Name}) missing Bearer security requirement.");
            }
        }
    }
}
