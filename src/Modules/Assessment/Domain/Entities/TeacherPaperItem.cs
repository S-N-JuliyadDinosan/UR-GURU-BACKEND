namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class TeacherPaperItem
{
    public Guid TeacherPaperItemId { get; set; }
    public Guid? PaperVersionId { get; set; }
    public Guid? TranslationId { get; set; }
    public Guid? AnswerKeyId { get; set; }
    public short? ItemOrder { get; set; }
    public decimal? Marks { get; set; }
    public string? ContentSnapshotHash { get; set; }
}
