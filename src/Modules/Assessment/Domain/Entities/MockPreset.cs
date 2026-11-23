namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class MockPreset
{
    public Guid PresetId { get; set; }
    public Guid? SubjectId { get; set; }
    public int? QuestionCount { get; set; }
    public int? DurationMinutes { get; set; }
    public string? DifficultyPolicy { get; set; }
    public string? Status { get; set; }
    public string? DisplayName { get; set; }
    public int? RetakeLimit { get; set; }
    public decimal? MarksPerCorrect { get; set; }
    public decimal? MarksPerIncorrect { get; set; }
    public DateTime? PublishedAt { get; set; }
}
