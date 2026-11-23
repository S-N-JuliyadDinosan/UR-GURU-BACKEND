namespace URGuru.Modules.Profiles.Domain.Entities;

public sealed class StudentSubject
{
    public Guid StudentSubjectId { get; set; }
    public Guid? StudentId { get; set; }
    public Guid? SubjectId { get; set; }
    public short? AcademicYear { get; set; }
    public DateTime? SelectedAt { get; set; }
    public string? Status { get; set; }
    public DateTime? CreatedAt { get; set; }
}
