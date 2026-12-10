namespace URGuru.Integrations.ExamMunnodi.Contracts;

/// <summary>
/// PROVISIONAL CONTRACTS for external Exam Munnodi question catalogue adapter.
/// Note: Identifiers and response schemas are provisional and subject to change upon receiving
/// official third-party API documentation from Exam Munnodi maintainers.
/// </summary>
public sealed record ExamMunnodiTopicRef(string TopicId, string Name);

public sealed record ExamMunnodiQuestionSummary(
    string QuestionId,
    string TopicId,
    string Stem,
    IReadOnlyList<string> Options
);

public sealed record ExamMunnodiQuestionDetail(
    string QuestionId,
    string TopicId,
    string Stem,
    IReadOnlyList<string> Options,
    int? CorrectOptionIndex, // Redacted/null prior to exam submission
    string? Explanation // Redacted/null prior to exam submission
);
