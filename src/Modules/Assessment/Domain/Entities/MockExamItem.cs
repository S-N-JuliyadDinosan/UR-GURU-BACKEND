namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class MockExamItem
{
    public Guid ExamItemId { get; set; }
    public Guid? MockExamId { get; set; }
    public Guid? TranslationId { get; set; }
    public Guid? AnswerKeyId { get; set; }
    public short? ItemOrder { get; set; }
    public decimal? Marks { get; set; }
    public string? ContentSnapshotHash { get; set; }
    public DateTime? CreatedAt { get; set; }
}
