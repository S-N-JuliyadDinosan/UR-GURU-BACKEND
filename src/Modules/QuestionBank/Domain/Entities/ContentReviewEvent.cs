namespace URGuru.Modules.QuestionBank.Domain.Entities;

public sealed class ContentReviewEvent
{
    public Guid ReviewEventId { get; set; }
    public Guid? TranslationId { get; set; }
    public Guid? VideoId { get; set; }
    public Guid? ReviewerUserId { get; set; }
    public string? Decision { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? PreviousStatus { get; set; }
    public string? NewStatus { get; set; }
    public string? ReviewNotesRef { get; set; }
}
