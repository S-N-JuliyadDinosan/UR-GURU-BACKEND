namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class TeacherPaper
{
    public Guid TeacherPaperId { get; set; }
    public Guid? TeacherId { get; set; }
    public Guid? SubjectId { get; set; }
    public string? Status { get; set; }
    public DateTime? CreatedAt { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? ArchivedAt { get; set; }
}
