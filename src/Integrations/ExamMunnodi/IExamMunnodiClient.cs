using URGuru.Integrations.ExamMunnodi.Contracts;

namespace URGuru.Integrations.ExamMunnodi;

/// <summary>
/// UR GURU consumes Exam Munnodi external APIs for XACT MCQ questions, practice, and mock exams.
/// UR GURU does not own Exam Munnodi source code and does not implement local question authoring.
/// All methods are provisional until verified against the official Exam Munnodi API documentation.
/// </summary>
public interface IExamMunnodiClient
{
    Task<IReadOnlyList<ExamMunnodiQuestionSummary>> GetQuestionsByTopicAsync(string topicId, CancellationToken cancellationToken = default);
    Task<ExamMunnodiQuestionDetail?> GetQuestionDetailAsync(string questionId, CancellationToken cancellationToken = default);
}
