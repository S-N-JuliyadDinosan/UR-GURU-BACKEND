using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Api.Xact;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class AssignmentDemoSeeder(URGuruDbContext db)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public async Task SeedAsync(DemoSeedContext ctx)
    {
        if (!ctx.Options.EnableXactData)
        {
            return;
        }

        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;

        var approvedTeachers = ctx.Teachers
            .Where(t => t.Profile.VerificationStatus == VerificationStatus.Approved)
            .ToList();
        var activeBatches = ctx.Batches
            .Where(b => b.Status is BatchStatus.Ongoing or BatchStatus.Scheduled)
            .ToList();

        if (approvedTeachers.Count == 0 || activeBatches.Count == 0 || ctx.Concepts.Count == 0)
        {
            ctx.Warnings.Add("Prerequisites for XactAssignments missing (approved teachers/batches/question concepts). Skipping XactAssignments.");
            return;
        }

        var offeringsById = ctx.Offerings.ToDictionary(o => o.Id);
        var enrolledByBatch = ctx.Enrollments
            .Where(e => e.Status == EnrollmentStatus.Active)
            .GroupBy(e => e.BatchId)
            .ToDictionary(g => g.Key, g => g.Select(e => e.StudentId).Distinct().ToList());

        var targetAssignments = Math.Clamp(ctx.Options.AssignmentCount, 1, 50);
        var targetStudentLinks = Math.Clamp(ctx.Options.AssignmentStudentCount, 1, 200);
        var createdStudentLinks = 0;

        // Pre-load translation & answer key lookup for TeacherPaper snapshots
        var conceptIds = ctx.Concepts.Select(c => c.Id).ToList();
        var translationsByConcept = (await db.XactQuestionTranslations
            .Include(t => t.AnswerKeys)
            .Where(t => conceptIds.Contains(t.QuestionConceptId) && t.IsActive && t.ApprovalStatus == "Approved")
            .ToListAsync(ct))
            .GroupBy(t => t.QuestionConceptId)
            .ToDictionary(g => g.Key, g => g.First());

        for (var i = 1; i <= targetAssignments; i++)
        {
            var batch = activeBatches[(i - 1) % activeBatches.Count];
            if (!offeringsById.TryGetValue(batch.ClassOfferingId, out var offering)) continue;

            var teacherProfileId = offering.TeacherProfileId;
            var subjectId = offering.ClassSubjects.FirstOrDefault()?.SubjectId ?? DemoSeedConstants.BioSubjectId;

            var assignmentId = DemoSeedConstants.GuidFor($"xact-assignment:{i:D2}:{batch.Id:N}");
            var existingAssignment = await db.XactAssignments
                .Include(a => a.AssignmentStudents)
                .FirstOrDefaultAsync(a => a.Id == assignmentId, ct);

            if (existingAssignment is not null)
            {
                ctx.Assignments.Add(existingAssignment);
                ctx.Track("XactAssignments", existingAssignment.Id, false);
                createdStudentLinks += existingAssignment.AssignmentStudents.Count;
                continue;
            }

            // Build or resolve dedicated TeacherPaper XactExam for this batch assignment
            var paperExamId = DemoSeedConstants.GuidFor($"xact-teacher-paper:{i:D2}:{teacherProfileId:N}");
            var paperExam = await db.XactExams
                .Include(e => e.Questions)
                .FirstOrDefaultAsync(e => e.Id == paperExamId, ct);

            if (paperExam is null)
            {
                var matchingConcepts = ctx.Concepts
                    .Where(c => c.SubjectId == subjectId && translationsByConcept.ContainsKey(c.Id))
                    .Take(5)
                    .ToList();

                if (matchingConcepts.Count == 0)
                {
                    matchingConcepts = ctx.Concepts.Where(c => translationsByConcept.ContainsKey(c.Id)).Take(5).ToList();
                }

                if (matchingConcepts.Count == 0) continue;

                paperExam = new XactExam
                {
                    Id = paperExamId,
                    ExamType = "TeacherPaper",
                    SubjectId = subjectId,
                    Medium = offering.Medium,
                    OwnerTeacherId = teacherProfileId,
                    Title = $"Weekly Assessment #{i:D2}: {offering.Title.Split('-')[0].Trim()}",
                    IsTimed = true,
                    DurationMinutes = 20,
                    QuestionCount = matchingConcepts.Count,
                    ScoringPolicyVersion = "XACT-POLICY-2026.1",
                    MarksPerCorrect = 2.00m,
                    NegativeMarksPerIncorrect = 0.00m,
                    MaxScore = matchingConcepts.Count * 2.00m,
                    RevealPolicy = "ScoreAndExplanationsAfterSubmit",
                    GracePeriodSeconds = 5,
                    AllowDifficultyFilter = false,
                    Status = XactExamStatus.Published,
                    CreatedAtUtc = now.AddDays(-(20 - (i % 15)))
                };

                for (var pos = 0; pos < matchingConcepts.Count; pos++)
                {
                    var c = matchingConcepts[pos];
                    var tr = translationsByConcept[c.Id];
                    var ak = tr.AnswerKeys.First(a => a.IsActive);
                    paperExam.Questions.Add(new XactExamQuestion
                    {
                        Id = DemoSeedConstants.GuidFor($"xact-tp-q:{paperExamId:N}:{pos + 1}"),
                        ExamId = paperExamId,
                        ExternalQuestionSourceId = c.ExternalQuestionSourceId,
                        ExternalQuestionId = c.CanonicalQuestionKey,
                        TranslationId = tr.TranslationKey,
                        TranslationVersion = tr.VersionNumber,
                        AnswerKeyVersionId = ak.AnswerKeyCode,
                        AnswerKeyVersion = ak.VersionNumber,
                        TopicId = c.TopicId,
                        TopicName = c.TopicName,
                        Difficulty = c.Difficulty,
                        SourcePaperYear = c.SourcePaperYear,
                        SourceAttribution = c.Attribution,
                        StemSnapshot = tr.Stem,
                        OptionsJsonSnapshot = tr.OptionsJson,
                        CorrectOptionIdSnapshot = ak.CorrectOptionId,
                        WrittenExplanationSnapshot = ak.WrittenExplanation,
                        Position = pos + 1
                    });
                }

                db.XactExams.Add(paperExam);
            }

            var assignedAt = now.AddDays(-(18 - (i % 14)));
            var dueAt = i <= 14 ? now.AddDays(3 + (i % 10)) : now.AddDays(-2); // Last 6 past-due / closed
            var assignmentStatus = i > 17 ? XactAssignmentStatus.Closed : XactAssignmentStatus.Active;

            var assignment = new XactAssignment
            {
                Id = assignmentId,
                ExamId = paperExam.Id,
                TeacherProfileId = teacherProfileId,
                BatchId = batch.Id,
                AssignedAtUtc = assignedAt,
                DueAtUtc = dueAt,
                Status = assignmentStatus
            };

            // Assign to students enrolled in this batch (or top active students)
            enrolledByBatch.TryGetValue(batch.Id, out var batchStudents);
            var targetStudents = batchStudents is { Count: > 0 }
                ? batchStudents.Take(4).ToList()
                : ctx.Students.Where(s => s.User.Email != DemoSeedConstants.StudentNewEmail).Take(3).Select(s => s.Profile.Id).ToList();

            var orderedQs = paperExam.Questions.OrderBy(q => q.Position).ToList();

            for (var stIdx = 0; stIdx < targetStudents.Count; stIdx++)
            {
                if (createdStudentLinks >= targetStudentLinks && stIdx > 0)
                {
                    break;
                }

                var studentId = targetStudents[stIdx];
                Guid? completedAttemptId = null;
                DateTimeOffset? completedAt = null;

                // ~55% completed attempts with scored breakdown, ~45% pending / overdue
                if ((i + stIdx) % 2 == 0)
                {
                    var attId = DemoSeedConstants.GuidFor($"xact-assign-att:{assignmentId:N}:{studentId:N}");
                    completedAt = assignedAt.AddDays(1);
                    var correctCount = Math.Max(1, orderedQs.Count - ((i + stIdx) % 2));
                    var incorrectCount = orderedQs.Count - correctCount;
                    var breakdown = orderedQs
                        .GroupBy(q => (q.TopicId, q.TopicName))
                        .Select(g => new XactTopicBreakdownDto(
                            g.Key.TopicId,
                            g.Key.TopicName,
                            g.Count(),
                            correctCount,
                            incorrectCount,
                            0,
                            Math.Round(correctCount * 100m / Math.Max(1, g.Count()), 2),
                            g.Count() < 3))
                        .ToList();

                    var attempt = new XactAttempt
                    {
                        Id = attId,
                        ExamId = paperExam.Id,
                        StudentId = studentId,
                        StartedAtUtc = completedAt.Value.AddMinutes(-15),
                        DeadlineAtUtc = completedAt.Value.AddMinutes(5),
                        SubmittedAtUtc = completedAt,
                        Status = XactAttemptStatus.Submitted,
                        Score = correctCount * paperExam.MarksPerCorrect,
                        MaxScore = paperExam.MaxScore,
                        PolicyVersionSnapshot = paperExam.ScoringPolicyVersion,
                        ScoringSummaryJson = JsonSerializer.Serialize(breakdown, WebJson),
                        CorrectCount = correctCount,
                        IncorrectCount = incorrectCount,
                        UnansweredCount = 0
                    };
                    db.XactAttempts.Add(attempt);
                    completedAttemptId = attId;
                    ctx.Track("XactAttempts", attempt.Id, true);
                }

                var link = new XactAssignmentStudent
                {
                    Id = DemoSeedConstants.GuidFor($"xact-assign-st:{assignmentId:N}:{studentId:N}"),
                    AssignmentId = assignmentId,
                    StudentId = studentId,
                    AssignedAtUtc = assignedAt,
                    CompletedAtUtc = completedAt,
                    AttemptId = completedAttemptId
                };
                assignment.AssignmentStudents.Add(link);
                ctx.Track("XactAssignmentStudents", link.Id, true);
                createdStudentLinks++;
            }

            db.XactAssignments.Add(assignment);
            ctx.Assignments.Add(assignment);
            ctx.Track("XactAssignments", assignment.Id, true);
        }

        await db.SaveChangesAsync(ct);
    }
}
