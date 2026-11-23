namespace URGuru.Modules.QuestionBank.Domain.Entities;

public sealed class AnswerKeyVersion
{
    public Guid AnswerKeyId { get; set; }
    public Guid? QuestionId { get; set; }
    public Guid? CorrectCanonicalOptionId { get; set; }
    public int? VersionNo { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public string? Status { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? JustificationRef { get; set; }
    public bool? IsCurrent { get; set; }
    public DateTime? CreatedAt { get; set; }
}
