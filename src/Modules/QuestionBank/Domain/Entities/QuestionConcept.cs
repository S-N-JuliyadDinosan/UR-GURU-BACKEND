namespace URGuru.Modules.QuestionBank.Domain.Entities;

public sealed class QuestionConcept
{
    public Guid QuestionId { get; set; }
    public Guid? PaperSourceId { get; set; }
    public Guid? SyllabusId { get; set; }
    public Guid? TopicId { get; set; }
    public string? Difficulty { get; set; }
    public string? ApprovalStatus { get; set; }
    public string? SourceQuestionNumber { get; set; }
    public decimal? Marks { get; set; }
    public string? TagCodesJson { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
