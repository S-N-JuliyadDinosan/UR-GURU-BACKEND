namespace URGuru.Modules.QuestionBank.Domain.Entities;

public sealed class ExplanationText
{
    public Guid ExplanationTextId { get; set; }
    public Guid? TranslationId { get; set; }
    public Guid? AnswerKeyId { get; set; }
    public int? VersionNo { get; set; }
    public string? BodyRef { get; set; }
    public string? Status { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string? RichTextFormat { get; set; }
}
