namespace URGuru.Api.Xact;

public sealed class XactPolicyOptions
{
    public const string SectionName = "XactPolicy";

    public string PolicyVersion { get; set; } = string.Empty;
    public int[] AllowedQuestionCounts { get; set; } = [];
    public int[] AllowedDurationMinutes { get; set; } = [];
    public decimal? MarksPerCorrect { get; set; }
    public decimal? NegativeMarksPerIncorrect { get; set; }
    public int? MaxAttemptsPerExam { get; set; }
    public bool AllowUnlimitedAttempts { get; set; }
    public int GracePeriodSeconds { get; set; }
    public string RevealPolicy { get; set; } = string.Empty; // ScoreAndExplanationsAfterSubmit | ScoreOnlyAfterSubmit
    public string ExpireBehavior { get; set; } = string.Empty; // AutoSubmitSavedAnswers | ExpireWithoutScoring
    public bool AllowDifficultyFilter { get; set; }

    public (bool IsValid, string? BlockedReason) ValidateConfigured()
    {
        if (string.IsNullOrWhiteSpace(PolicyVersion))
        {
            return (false, "XACT academic scoring and timing policy is not configured or approved (PolicyVersion missing; pending OD-10).");
        }
        if (AllowedQuestionCounts is null || AllowedQuestionCounts.Length == 0 || AllowedQuestionCounts.Any(c => c <= 0))
        {
            return (false, "XACT allowed question count presets are not configured (pending OD-10).");
        }
        if (AllowedDurationMinutes is null || AllowedDurationMinutes.Length == 0 || AllowedDurationMinutes.Any(d => d <= 0))
        {
            return (false, "XACT exam duration presets are not configured (pending OD-10).");
        }
        if (!MarksPerCorrect.HasValue || MarksPerCorrect.Value <= 0)
        {
            return (false, "XACT marks per correct answer are not configured (pending OD-10).");
        }
        if (!NegativeMarksPerIncorrect.HasValue || NegativeMarksPerIncorrect.Value < 0)
        {
            return (false, "XACT negative marking policy is not configured (pending OD-10).");
        }
        if (!AllowUnlimitedAttempts && (!MaxAttemptsPerExam.HasValue || MaxAttemptsPerExam.Value <= 0))
        {
            return (false, "XACT attempt limit policy is not configured (pending OD-10).");
        }
        if (GracePeriodSeconds < 0)
        {
            return (false, "XACT grace period must be non-negative.");
        }
        if (RevealPolicy is not ("ScoreAndExplanationsAfterSubmit" or "ScoreOnlyAfterSubmit"))
        {
            return (false, "XACT answer reveal policy is not configured or unsupported (pending OD-10).");
        }
        if (ExpireBehavior is not ("AutoSubmitSavedAnswers" or "ExpireWithoutScoring"))
        {
            return (false, "XACT attempt expiry policy is not configured or unsupported (pending OD-10).");
        }
        return (true, null);
    }
}
