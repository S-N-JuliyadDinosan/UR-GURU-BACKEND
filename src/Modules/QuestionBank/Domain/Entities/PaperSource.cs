namespace URGuru.Modules.QuestionBank.Domain.Entities;

public sealed class PaperSource
{
    public Guid PaperSourceId { get; set; }
    public int? ExamYear { get; set; }
    public Guid? SubjectId { get; set; }
    public string? MediumCode { get; set; }
    public string? RightsStatus { get; set; }
    public string? Attribution { get; set; }
    public string? PaperCode { get; set; }
    public string? PaperType { get; set; }
    public string? SourceDocumentRef { get; set; }
    public string? RightsEvidenceRef { get; set; }
    public DateTime? RightsVerifiedAt { get; set; }
    public string? ImportBatchRef { get; set; }
}
