namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class ExamResult
{
    public Guid ResultId { get; set; }
    public Guid? AttemptId { get; set; }
    public string? ScoringPolicyVersion { get; set; }
    public int? CorrectCount { get; set; }
    public int? IncorrectCount { get; set; }
    public int? UnansweredCount { get; set; }
    public decimal? Score { get; set; }
    public DateTime? FinalizedAt { get; set; }
    public int? TotalQuestions { get; set; }
    public decimal? MaximumScore { get; set; }
    public decimal? Percentage { get; set; }
    public string? TopicBreakdownRef { get; set; }
    public DateTime? RegradedAt { get; set; }
    public bool? IsFinal { get; set; }
}
