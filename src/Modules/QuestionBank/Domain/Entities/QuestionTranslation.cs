namespace URGuru.Modules.QuestionBank.Domain.Entities;

public sealed class QuestionTranslation
{
    public Guid TranslationId { get; set; }
    public Guid? QuestionId { get; set; }
    public string? MediumCode { get; set; }
    public int? VersionNo { get; set; }
    public string? ContentRef { get; set; }
    public string? Status { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string? ContentChecksum { get; set; }
    public string? ReviewerCommentRef { get; set; }
}
