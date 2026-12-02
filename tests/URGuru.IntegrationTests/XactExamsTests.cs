using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using URGuru.Api.Identity;
using URGuru.Api.Persistence;
using URGuru.Api.Xact;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.QuestionBank.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class XactExamsTests
{
    private static readonly Guid BioStreamId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private static Action<IServiceCollection> ConfigureValidPolicy(
        string revealPolicy = "ScoreAndExplanationsAfterSubmit",
        string expireBehavior = "AutoSubmitSavedAnswers",
        decimal marksPerCorrect = 2.0m,
        decimal negativeMarks = 0.5m,
        int maxAttempts = 2)
    {
        return services =>
        {
            services.PostConfigure<XactPolicyOptions>(o =>
            {
                o.PolicyVersion = "XACT-POLICY-2026.1";
                o.AllowedQuestionCounts = [2, 5, 10];
                o.AllowedDurationMinutes = [15, 30, 60];
                o.MarksPerCorrect = marksPerCorrect;
                o.NegativeMarksPerIncorrect = negativeMarks;
                o.MaxAttemptsPerExam = maxAttempts;
                o.AllowUnlimitedAttempts = false;
                o.GracePeriodSeconds = 5;
                o.RevealPolicy = revealPolicy;
                o.ExpireBehavior = expireBehavior;
                o.AllowDifficultyFilter = true;
            });
        };
    }

    private static async Task<string> RegisterStudentAndLoginAsync(
        HttpClient client,
        AuthFlowTests.AuthHost host,
        string email,
        string medium = "English")
    {
        var req = new RegisterStudentRequest(email, "Valid!Pass123", "Student Tester", 12, medium, BioStreamId, null, null);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/student", req)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);

        var tokens = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        return tokens.AccessToken;
    }

    private static async Task<string> CreateTeacherTokenAsync(AuthFlowTests.AuthHost host, HttpClient client, string email)
    {
        var reg = new RegisterTeacherRequest(email, "Valid!Pass123", "Teacher NonStudent", "199112345679",
            "Bio Teacher", new DateOnly(1991, 4, 10), "+94770000111", "Colombo");
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/teacher", reg)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);
        return (await AuthFlowTests.Login(client, email, "Valid!Pass123")).AccessToken;
    }

    [Fact]
    public async Task Unconfigured_policy_fails_closed_on_availability_and_exam_creation()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterStudentAndLoginAsync(client, host, "policy.missing@example.test", "English");
        await XactSourceTests.SeedApprovedBiologyCatalogAsync(host.Services, "English", questionCount: 5);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var availability = await client.GetFromJsonAsync<XactAvailabilityResponse>("/api/v1/xact/availability");
        Assert.NotNull(availability);
        Assert.False(availability.PolicyConfigured);
        Assert.Contains("OD-10", availability.PolicyBlockedReason);

        var createResp = await client.PostAsJsonAsync("/api/v1/xact/exams", new CreateXactExamRequest(
            Mode: "Mock",
            SubjectId: XactSourceTests.BioSubjectId,
            Medium: "English",
            PaperId: null,
            TopicIds: ["BIO-CELL"],
            Difficulty: null,
            QuestionCount: 5,
            DurationMinutes: 30,
            IsTimed: true));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, createResp.StatusCode);
    }

    [Fact]
    public async Task End_to_end_exam_lifecycle_scoring_snapshot_isolation_and_audit_work_accurately()
    {
        using var host = new AuthFlowTests.AuthHost(customizeServices: ConfigureValidPolicy());
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var studentToken = await RegisterStudentAndLoginAsync(client, host, "e2e.student@example.test", "English");
        var otherStudentToken = await RegisterStudentAndLoginAsync(client, host, "other.student@example.test", "English");
        var teacherToken = await CreateTeacherTokenAsync(host, client, "nonstudent.teacher@example.test");

        var (_, paper) = await XactSourceTests.SeedApprovedBiologyCatalogAsync(host.Services, "English", questionCount: 5);

        // Role check: teacher is forbidden from student XACT exam endpoints
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/xact/availability")).StatusCode);

        // Student availability shows configured presets & approved paper
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var availability = await client.GetFromJsonAsync<XactAvailabilityResponse>("/api/v1/xact/availability");
        Assert.NotNull(availability);
        Assert.True(availability.PolicyConfigured);
        Assert.Single(availability.ApprovedPapers);
        Assert.Single(availability.ApprovedTopics);
        Assert.Equal(5, availability.ApprovedTopics[0].AvailableQuestionCount);

        // MVP-10-001: Create Practice Exam with ClientRequestId idempotency
        var reqId = "create-req-001";
        var createPayload = new CreateXactExamRequest(
            Mode: "Practice",
            SubjectId: XactSourceTests.BioSubjectId,
            Medium: "English",
            PaperId: paper.Id,
            TopicIds: null,
            Difficulty: null,
            QuestionCount: 5,
            DurationMinutes: 30,
            IsTimed: true,
            Title: null,
            ClientRequestId: reqId);

        var createResp1 = await client.PostAsJsonAsync("/api/v1/xact/exams", createPayload);
        Assert.Equal(HttpStatusCode.Created, createResp1.StatusCode);
        var exam1 = await createResp1.Content.ReadFromJsonAsync<XactExamSummaryResponse>();
        Assert.NotNull(exam1);
        Assert.Equal(5, exam1.QuestionCount);
        Assert.Equal(10.0m, exam1.MaxScore); // 5 * 2.0m

        // Retry with same ClientRequestId returns existing exam cleanly without duplicate
        var createResp2 = await client.PostAsJsonAsync("/api/v1/xact/exams", createPayload);
        Assert.Equal(HttpStatusCode.OK, createResp2.StatusCode);
        var exam2 = await createResp2.Content.ReadFromJsonAsync<XactExamSummaryResponse>();
        Assert.Equal(exam1.ExamId, exam2!.ExamId);

        // MVP-10-002: Fetch exam questions without leaking answers
        var rawExamJson = await client.GetStringAsync($"/api/v1/xact/exams/{exam1.ExamId}");
        Assert.DoesNotContain("opt-b", rawExamJson.Replace("\"optionId\":\"opt-b\"", "", StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CorrectOptionId", rawExamJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WrittenExplanation", rawExamJson, StringComparison.OrdinalIgnoreCase);

        var examDetail = await client.GetFromJsonAsync<XactExamDetailResponse>($"/api/v1/xact/exams/{exam1.ExamId}");
        Assert.NotNull(examDetail);
        Assert.Equal(5, examDetail.Questions.Count);
        Assert.Equal(5, examDetail.Questions.Select(q => q.ExternalQuestionId).Distinct().Count()); // no duplicate canonical questions

        // Cross-student isolation (403 Forbidden)
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherStudentToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/xact/exams/{exam1.ExamId}")).StatusCode);

        // Back to owner
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        // Result cannot be fetched before submit
        // Start attempt MVP-10-003
        var startResp1 = await client.PostAsync($"/api/v1/xact/exams/{exam1.ExamId}/attempts", null);
        Assert.Equal(HttpStatusCode.Created, startResp1.StatusCode);
        var attempt1 = await startResp1.Content.ReadFromJsonAsync<XactAttemptStateResponse>();
        Assert.NotNull(attempt1);
        Assert.False(attempt1.Resumed);
        Assert.Equal("InProgress", attempt1.Status);
        var initialDeadline = attempt1.DeadlineAtUtc;

        // Mutate underlying question translation & answer key AFTER exam snapshot was created:
        // existing exam & attempt MUST remain immune to upstream edits.
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var key = await db.XactAnswerKeyVersions.FirstAsync();
            key.CorrectOptionId = "opt-d";
            key.WrittenExplanation = "Mutated explanation after snapshot";
            var tr = await db.XactQuestionTranslations.FirstAsync();
            tr.Stem = "Mutated upstream stem";
            await db.SaveChangesAsync();
        }

        // Advance clock by 2 minutes; resuming should keep original deadline & AttemptId
        host.Clock.Advance(TimeSpan.FromMinutes(2));
        var startResp2 = await client.PostAsync($"/api/v1/xact/exams/{exam1.ExamId}/attempts", null);
        Assert.Equal(HttpStatusCode.OK, startResp2.StatusCode);
        var attemptResumed = await startResp2.Content.ReadFromJsonAsync<XactAttemptStateResponse>();
        Assert.NotNull(attemptResumed);
        Assert.True(attemptResumed.Resumed);
        Assert.Equal(attempt1.AttemptId, attemptResumed.AttemptId);
        Assert.Equal(initialDeadline, attemptResumed.DeadlineAtUtc);
        Assert.InRange(attemptResumed.RemainingSeconds, 27 * 60, 28 * 60);

        // Before submit, result endpoint returns 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/result")).StatusCode);

        // Another student cannot read/save/submit/view result for this attempt
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherStudentToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/result")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        // MVP-10-005: Autosave answers: 2 correct (opt-b), 1 incorrect (opt-a), 2 unanswered
        var q1 = examDetail.Questions[0].ExamQuestionId;
        var q2 = examDetail.Questions[1].ExamQuestionId;
        var q3 = examDetail.Questions[2].ExamQuestionId;

        var saveQ1 = await client.PutAsJsonAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/answers/{q1}",
            new SaveXactAnswerRequest("opt-b", ClientSequence: 10, IdempotencyKey: "k-q1-10"));
        Assert.Equal(HttpStatusCode.OK, saveQ1.StatusCode);

        // Stale sequence (< 10) must NOT overwrite the newer saved option
        var staleQ1 = await client.PutAsJsonAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/answers/{q1}",
            new SaveXactAnswerRequest("opt-a", ClientSequence: 5, IdempotencyKey: "k-q1-05"));
        Assert.Equal(HttpStatusCode.OK, staleQ1.StatusCode);
        var stalePayload = await staleQ1.Content.ReadFromJsonAsync<XactSaveAnswerResponse>();
        Assert.True(stalePayload!.IgnoredStaleRetry);
        Assert.Equal("opt-b", stalePayload.SelectedOptionId);

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/answers/{q2}",
            new SaveXactAnswerRequest("opt-b", ClientSequence: 11, IdempotencyKey: "k-q2-11"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/answers/{q3}",
            new SaveXactAnswerRequest("opt-a", ClientSequence: 12, IdempotencyKey: "k-q3-12"))).StatusCode);

        // Reject invalid option id (400)
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/answers/{q3}",
            new SaveXactAnswerRequest("opt-nonexistent", ClientSequence: 13))).StatusCode);

        // MVP-10-004: Read attempt state verifies saved selections persisted
        var state = await client.GetFromJsonAsync<XactAttemptStateResponse>($"/api/v1/xact/attempts/{attempt1.AttemptId}");
        Assert.NotNull(state);
        Assert.Equal(3, state.SavedAnswers.Count);
        Assert.Equal("opt-b", state.SavedAnswers.First(a => a.ExamQuestionId == q1).SelectedOptionId);
        Assert.DoesNotContain(state.Questions, q => q.Stem.Contains("Mutated upstream stem"));

        // MVP-10-006: Single-submit & exact scoring (2*2.0 - 1*0.5 = 3.5 / 10.0)
        host.Clock.Advance(TimeSpan.FromMinutes(3));
        var submit1 = await client.PostAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/submit", null);
        Assert.Equal(HttpStatusCode.OK, submit1.StatusCode);
        var res1 = await submit1.Content.ReadFromJsonAsync<XactAttemptResultResponse>();
        Assert.NotNull(res1);
        Assert.Equal("Submitted", res1.Status);
        Assert.Equal(3.50m, res1.Score);
        Assert.Equal(10.00m, res1.MaxScore);
        Assert.Equal(2, res1.CorrectCount);
        Assert.Equal(1, res1.IncorrectCount);
        Assert.Equal(2, res1.UnansweredCount);
        Assert.Equal(res1.TotalQuestions, res1.CorrectCount + res1.IncorrectCount + res1.UnansweredCount);
        Assert.Equal(40.00m, res1.AccuracyPercent); // 2/5 * 100
        Assert.True(res1.ExplanationsRevealed);
        Assert.Equal("opt-b", res1.Questions[0].CorrectOptionId);
        Assert.DoesNotContain("Mutated explanation", res1.Questions[0].WrittenExplanation);

        // Repeat submit is idempotent (same score, does not double-score)
        var submit2 = await client.PostAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/submit", null);
        Assert.Equal(HttpStatusCode.OK, submit2.StatusCode);
        var res2 = await submit2.Content.ReadFromJsonAsync<XactAttemptResultResponse>();
        Assert.Equal(res1.Score, res2!.Score);

        // Late save after submit rejected with 409 Conflict
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/v1/xact/attempts/{attempt1.AttemptId}/answers/{q1}",
            new SaveXactAnswerRequest("opt-c", ClientSequence: 99))).StatusCode);

        // MVP-10-007: Result endpoint returns same final result
        var fetchedResult = await client.GetFromJsonAsync<XactAttemptResultResponse>($"/api/v1/xact/attempts/{attempt1.AttemptId}/result");
        Assert.Equal(res1.Score, fetchedResult!.Score);
        Assert.Single(fetchedResult.TopicBreakdown);

        // MVP-10-008: Attempt history lists the completed attempt
        var history = await client.GetFromJsonAsync<XactPagedResult<XactAttemptHistoryItemResponse>>("/api/v1/xact/me/attempts?page=1&pageSize=10");
        Assert.NotNull(history);
        var item = Assert.Single(history.Items);
        Assert.Equal(attempt1.AttemptId, item.AttemptId);
        Assert.Equal(3.50m, item.Score);
        Assert.Equal("Submitted", item.Status);

        // Verify audit trail captured exam/attempt events without leaking option answers or answer keys
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var audits = await db.AuditLogs.Where(a => a.ActionType.StartsWith("Xact")).ToListAsync();
            Assert.Contains(audits, a => a.ActionType == "XactExam:Created");
            Assert.Contains(audits, a => a.ActionType == "XactAttempt:Submitted");
            Assert.All(audits, a =>
            {
                Assert.DoesNotContain("CorrectOptionId", a.AfterData ?? string.Empty, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("SelectedOption", a.AfterData ?? string.Empty, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("opt-b", a.Description, StringComparison.OrdinalIgnoreCase);
            });
        }
    }

    [Fact]
    public async Task Medium_enforcement_insufficient_pool_and_unapproved_rights_are_rejected_cleanly()
    {
        using var host = new AuthFlowTests.AuthHost(customizeServices: ConfigureValidPolicy());
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // Student registered in Tamil medium
        var tamilToken = await RegisterStudentAndLoginAsync(client, host, "tamil.student@example.test", "Tamil");
        // Seed 5 English questions and 1 Tamil question
        var (_, enPaper) = await XactSourceTests.SeedApprovedBiologyCatalogAsync(host.Services, "English", questionCount: 5, keyPrefix: "EN-POOL");
        await XactSourceTests.SeedApprovedBiologyCatalogAsync(host.Services, "Tamil", questionCount: 1, keyPrefix: "TA-POOL");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tamilToken);

        // Omitting Medium defaults to Tamil student medium and must NOT fall back to English pool
        var defaultMediumResp = await client.PostAsJsonAsync("/api/v1/xact/exams", new CreateXactExamRequest(
            Mode: "Mock",
            SubjectId: XactSourceTests.BioSubjectId,
            Medium: null,
            PaperId: null,
            TopicIds: ["BIO-CELL"],
            Difficulty: null,
            QuestionCount: 2,
            DurationMinutes: 15));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, defaultMediumResp.StatusCode);

        // Requesting English paper under Tamil medium returns 422
        var mismatchPaperResp = await client.PostAsJsonAsync("/api/v1/xact/exams", new CreateXactExamRequest(
            Mode: "Practice",
            SubjectId: XactSourceTests.BioSubjectId,
            Medium: "Tamil",
            PaperId: enPaper.Id,
            TopicIds: null,
            Difficulty: null,
            QuestionCount: 2,
            DurationMinutes: 15));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, mismatchPaperResp.StatusCode);

        // Requesting Sinhala (0 approved questions) must NOT fall back to English or Tamil
        var sinhalaResp = await client.PostAsJsonAsync("/api/v1/xact/exams", new CreateXactExamRequest(
            Mode: "Mock",
            SubjectId: XactSourceTests.BioSubjectId,
            Medium: "Sinhala",
            PaperId: null,
            TopicIds: ["BIO-CELL"],
            Difficulty: null,
            QuestionCount: 2,
            DurationMinutes: 15));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinhalaResp.StatusCode);

        // Even when adding another English paper with unapproved translation, English remains strictly filtered by approval status
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var enConcepts = await db.XactQuestionTranslations.Where(t => t.Medium == "English").ToListAsync();
            foreach (var tr in enConcepts.Skip(1))
            {
                tr.ApprovalStatus = "Draft";
            }
            await db.SaveChangesAsync();
        }

        var unapprovedPoolResp = await client.PostAsJsonAsync("/api/v1/xact/exams", new CreateXactExamRequest(
            Mode: "Mock",
            SubjectId: XactSourceTests.BioSubjectId,
            Medium: "English",
            PaperId: null,
            TopicIds: ["BIO-CELL"],
            Difficulty: null,
            QuestionCount: 2,
            DurationMinutes: 15));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unapprovedPoolResp.StatusCode);
    }

    [Fact]
    public async Task Deadline_expiry_blocks_late_saves_and_auto_submits_under_policy()
    {
        using var host = new AuthFlowTests.AuthHost(customizeServices: ConfigureValidPolicy(
            revealPolicy: "ScoreOnlyAfterSubmit",
            expireBehavior: "AutoSubmitSavedAnswers",
            maxAttempts: 1));
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterStudentAndLoginAsync(client, host, "expiry.student@example.test", "English");
        await XactSourceTests.SeedApprovedBiologyCatalogAsync(host.Services, "English", questionCount: 2);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var createResp = await client.PostAsJsonAsync("/api/v1/xact/exams", new CreateXactExamRequest(
            Mode: "Mock",
            SubjectId: XactSourceTests.BioSubjectId,
            Medium: "English",
            PaperId: null,
            TopicIds: ["BIO-CELL"],
            Difficulty: null,
            QuestionCount: 2,
            DurationMinutes: 15));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var exam = await createResp.Content.ReadFromJsonAsync<XactExamSummaryResponse>();
        var examDetail = await client.GetFromJsonAsync<XactExamDetailResponse>($"/api/v1/xact/exams/{exam!.ExamId}");

        var startResp = await client.PostAsync($"/api/v1/xact/exams/{exam.ExamId}/attempts", null);
        var attempt = await startResp.Content.ReadFromJsonAsync<XactAttemptStateResponse>();

        // Save 1 correct answer before deadline
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(
            $"/api/v1/xact/attempts/{attempt!.AttemptId}/answers/{examDetail!.Questions[0].ExamQuestionId}",
            new SaveXactAnswerRequest("opt-b", ClientSequence: 1))).StatusCode);

        // Advance server clock beyond 15m + 5s grace period
        host.Clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(10));

        // Late save returns 409 Conflict
        var lateSaveResp = await client.PutAsJsonAsync(
            $"/api/v1/xact/attempts/{attempt.AttemptId}/answers/{examDetail.Questions[1].ExamQuestionId}",
            new SaveXactAnswerRequest("opt-b", ClientSequence: 2));
        Assert.Equal(HttpStatusCode.Conflict, lateSaveResp.StatusCode);

        // Fetching state reflects AutoSubmitted with 0 remaining seconds
        var expiredState = await client.GetFromJsonAsync<XactAttemptStateResponse>($"/api/v1/xact/attempts/{attempt.AttemptId}");
        Assert.Equal("AutoSubmitted", expiredState!.Status);
        Assert.Equal(0, expiredState.RemainingSeconds);

        // Result respects ScoreOnlyAfterSubmit reveal policy (hides CorrectOptionId & WrittenExplanation)
        var result = await client.GetFromJsonAsync<XactAttemptResultResponse>($"/api/v1/xact/attempts/{attempt.AttemptId}/result");
        Assert.NotNull(result);
        Assert.Equal("AutoSubmitted", result.Status);
        Assert.Equal(2.00m, result.Score); // 1 correct * 2.0, 1 unanswered
        Assert.False(result.ExplanationsRevealed);
        Assert.All(result.Questions, q =>
        {
            Assert.Null(q.CorrectOptionId);
            Assert.Null(q.WrittenExplanation);
        });

        // Second attempt blocked by MaxAttemptsPerExam = 1 (409 Conflict)
        var secondAttempt = await client.PostAsync($"/api/v1/xact/exams/{exam.ExamId}/attempts", null);
        Assert.Equal(HttpStatusCode.Conflict, secondAttempt.StatusCode);
    }
}
