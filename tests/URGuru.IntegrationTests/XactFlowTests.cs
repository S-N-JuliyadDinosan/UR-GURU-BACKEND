using System.Net;
using System.Net.Http.Json;
using URGuru.Api.Classes;
using URGuru.Api.Xact;
using URGuru.Integrations.Abstractions;
using Xunit;
using static URGuru.IntegrationTests.MvpTestKit;

namespace URGuru.IntegrationTests;

public sealed class XactFlowTests
{
    [Fact]
    public async Task Student_practice_exam_hides_answers_until_submitted_and_scores_server_side()
    {
        using var kit = new MvpTestKit();
        var (student, _, _) = await kit.Student("xact-student@example.test");
        var (other, _, _) = await kit.Student("xact-other@example.test");

        var papers = await Read<List<XactSourcePaper>>(await student.GetAsync(
            $"/api/v1/xact/catalog/papers?subjectId={ChemistryId}&medium=Tamil"), HttpStatusCode.OK);
        Assert.NotEmpty(papers);
        Assert.NotEmpty(await Read<List<XactSourceTopic>>(await student.GetAsync(
            $"/api/v1/xact/catalog/topics?subjectId={ChemistryId}"), HttpStatusCode.OK));
        var previewBody = await (await student.GetAsync(
            $"/api/v1/xact/catalog/questions?subjectId={ChemistryId}&limit=5")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("correct", previewBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("explanation", previewBody, StringComparison.OrdinalIgnoreCase);
        await Expect(await student.GetAsync("/api/v1/xact/catalog/status"), HttpStatusCode.Forbidden);

        await Expect(await student.PostAsJsonAsync("/api/v1/xact/exams", new CreateXactExamRequest(ChemistryId,
            "Practice", null, null, null, null, 5, 30, "Hard")), HttpStatusCode.BadRequest);
        var exam = await Read<XactExamResponse>(await student.PostAsJsonAsync("/api/v1/xact/exams",
            new CreateXactExamRequest(ChemistryId, "Practice", "Tamil", papers[0].PaperId, null, null, 5, 30, null)),
            HttpStatusCode.Created);
        Assert.Equal(5, exam.Questions.Count);
        var examBody = await (await student.GetAsync($"/api/v1/xact/exams/{exam.Id}")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("correct", examBody, StringComparison.OrdinalIgnoreCase);
        await Expect(await other.GetAsync($"/api/v1/xact/exams/{exam.Id}"), HttpStatusCode.NotFound);

        var attempt = await Read<XactAttemptResponse>(await student.PostAsync($"/api/v1/xact/exams/{exam.Id}/attempts", null),
            HttpStatusCode.Created);
        var resumed = await Read<XactAttemptResponse>(await student.PostAsync($"/api/v1/xact/exams/{exam.Id}/attempts", null),
            HttpStatusCode.OK);
        Assert.Equal(attempt.Id, resumed.Id);
        Assert.Equal(30 * 60, attempt.RemainingSeconds);
        await Expect(await student.GetAsync($"/api/v1/xact/attempts/{attempt.Id}/result"), HttpStatusCode.Conflict);

        foreach (var q in exam.Questions.Take(3))
            await Read<AttemptAnswerDto>(await student.PutAsJsonAsync(
                $"/api/v1/xact/attempts/{attempt.Id}/answers/{q.QuestionId}", new SaveAnswerRequest(0)), HttpStatusCode.OK);
        // Changing an answer is an idempotent overwrite, not a second row.
        await Read<AttemptAnswerDto>(await student.PutAsJsonAsync(
            $"/api/v1/xact/attempts/{attempt.Id}/answers/{exam.Questions[0].QuestionId}", new SaveAnswerRequest(1)),
            HttpStatusCode.OK);
        await Expect(await other.PutAsJsonAsync($"/api/v1/xact/attempts/{attempt.Id}/answers/{exam.Questions[0].QuestionId}",
            new SaveAnswerRequest(1)), HttpStatusCode.NotFound);
        var saved = await Read<XactAttemptResponse>(await student.GetAsync($"/api/v1/xact/attempts/{attempt.Id}"),
            HttpStatusCode.OK);
        Assert.Equal(3, saved.Answers.Count);

        var result = await Read<XactResultResponse>(await student.PostAsync($"/api/v1/xact/attempts/{attempt.Id}/submit", null),
            HttpStatusCode.OK);
        Assert.Equal("Submitted", result.Status);
        Assert.Equal(2, result.UnansweredCount);
        Assert.Equal(3, result.CorrectCount + result.IncorrectCount);
        Assert.Equal(Math.Round(result.CorrectCount * 100m / 5, 2), result.Score);
        Assert.All(result.Questions, q => Assert.NotNull(q.CorrectOption));
        Assert.All(result.Questions.Where(q => q.SelectedOption is not null),
            q => Assert.Equal(q.SelectedOption == q.CorrectOption ? "Correct" : "Incorrect", q.Outcome));
        // Submit is idempotent; answers are locked afterwards.
        var again = await Read<XactResultResponse>(await student.PostAsync($"/api/v1/xact/attempts/{attempt.Id}/submit", null),
            HttpStatusCode.OK);
        Assert.Equal(result.Score, again.Score);
        await Expect(await student.PutAsJsonAsync($"/api/v1/xact/attempts/{attempt.Id}/answers/{exam.Questions[4].QuestionId}",
            new SaveAnswerRequest(2)), HttpStatusCode.Conflict);

        var history = await Read<PagedResult<XactAttemptSummary>>(await student.GetAsync("/api/v1/xact/me/attempts"),
            HttpStatusCode.OK);
        Assert.Equal(result.Score, Assert.Single(history.Items).Score);
    }

    [Fact]
    public async Task Attempt_past_deadline_rejects_answers_and_times_out()
    {
        using var kit = new MvpTestKit();
        var (student, _, _) = await kit.Student("xact-late@example.test");
        var exam = await Read<XactExamResponse>(await student.PostAsJsonAsync("/api/v1/xact/exams",
            new CreateXactExamRequest(ChemistryId, "Mock", null, null, null, null, 3, 5, null)), HttpStatusCode.Created);
        var attempt = await Read<XactAttemptResponse>(await student.PostAsync($"/api/v1/xact/exams/{exam.Id}/attempts", null),
            HttpStatusCode.Created);
        kit.Host.Clock.Advance(TimeSpan.FromMinutes(6));
        await Expect(await student.PutAsJsonAsync($"/api/v1/xact/attempts/{attempt.Id}/answers/{exam.Questions[0].QuestionId}",
            new SaveAnswerRequest(1)), HttpStatusCode.Conflict);
        var state = await Read<XactAttemptResponse>(await student.GetAsync($"/api/v1/xact/attempts/{attempt.Id}"),
            HttpStatusCode.OK);
        Assert.Equal("TimedOut", state.Status);
        Assert.Equal(0, state.RemainingSeconds);
    }

    [Fact]
    public async Task Teacher_paper_assignment_is_limited_to_enrolled_students_and_reports_results()
    {
        using var kit = new MvpTestKit();
        var (_, adminId) = await kit.Admin();
        var (teacher, teacherProfileId, _) = await kit.ApprovedTeacher("xact-teacher@example.test");
        var (enrolled, enrolledId, _) = await kit.Student("xact-enrolled@example.test");
        var (stranger, strangerId, _) = await kit.Student("xact-stranger@example.test");
        var (_, batchId) = await kit.PublishedClassWithBatch(teacherProfileId);
        await kit.GrantEnrollment(enrolledId, batchId, adminId);

        var pool = await Read<List<XactQuestionPreview>>(await teacher.GetAsync(
            $"/api/v1/xact/catalog/questions?subjectId={ChemistryId}&limit=4"), HttpStatusCode.OK);
        await Expect(await teacher.PostAsJsonAsync("/api/v1/xact/teacher/papers", new CreateTeacherPaperRequest(
            "Bad", ChemistryId, "Tamil", 20, ["UNKNOWN-1"])), HttpStatusCode.BadRequest);
        var paper = await Read<TeacherPaperResponse>(await teacher.PostAsJsonAsync("/api/v1/xact/teacher/papers",
            new CreateTeacherPaperRequest("Unit test 1", ChemistryId, "Tamil", 20, pool.Select(q => q.QuestionId).ToList())),
            HttpStatusCode.Created);
        Assert.All(paper.Questions, q => Assert.NotNull(q.CorrectOption)); // owner view includes keys
        Assert.Single((await Read<PagedResult<TeacherPaperSummary>>(await teacher.GetAsync("/api/v1/xact/teacher/papers"),
            HttpStatusCode.OK)).Items);

        await Expect(await teacher.PostAsJsonAsync($"/api/v1/xact/teacher/papers/{paper.Id}/assign",
            new AssignPaperRequest([strangerId], null, null)), HttpStatusCode.BadRequest);
        var assigned = await Read<AssignPaperResponse>(await teacher.PostAsJsonAsync(
            $"/api/v1/xact/teacher/papers/{paper.Id}/assign", new AssignPaperRequest(null, batchId, null)), HttpStatusCode.OK);
        Assert.Equal(1, assigned.AssignedCount);
        var duplicate = await Read<AssignPaperResponse>(await teacher.PostAsJsonAsync(
            $"/api/v1/xact/teacher/papers/{paper.Id}/assign", new AssignPaperRequest([enrolledId], null, null)), HttpStatusCode.OK);
        Assert.Equal(0, duplicate.AssignedCount);
        Assert.Contains(enrolledId, duplicate.AlreadyAssigned);

        var mine = await Read<PagedResult<StudentAssignmentDto>>(await enrolled.GetAsync("/api/v1/xact/me/assignments"),
            HttpStatusCode.OK);
        Assert.Equal("NotStarted", Assert.Single(mine.Items).Status);
        await Expect(await stranger.GetAsync($"/api/v1/xact/exams/{paper.Id}"), HttpStatusCode.NotFound);
        var studentView = await (await enrolled.GetAsync($"/api/v1/xact/exams/{paper.Id}")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("correct", studentView, StringComparison.OrdinalIgnoreCase);

        var attempt = await Read<XactAttemptResponse>(await enrolled.PostAsync($"/api/v1/xact/exams/{paper.Id}/attempts", null),
            HttpStatusCode.Created);
        var answer = paper.Questions[0];
        await enrolled.PutAsJsonAsync($"/api/v1/xact/attempts/{attempt.Id}/answers/{answer.QuestionId}",
            new SaveAnswerRequest(answer.CorrectOption));
        await Read<XactResultResponse>(await enrolled.PostAsync($"/api/v1/xact/attempts/{attempt.Id}/submit", null),
            HttpStatusCode.OK);
        await Expect(await enrolled.PostAsync($"/api/v1/xact/exams/{paper.Id}/attempts", null), HttpStatusCode.Conflict);

        var results = await Read<AssignmentResultsResponse>(await teacher.GetAsync(
            $"/api/v1/xact/teacher/assignments/{assigned.AssignmentId}/results"), HttpStatusCode.OK);
        var row = Assert.Single(results.Students);
        Assert.Equal("Completed", row.Status);
        Assert.Equal(1, row.CorrectCount);
        Assert.Equal(25m, row.Score);
        Assert.Equal(1, results.CompletedCount);
    }
}
