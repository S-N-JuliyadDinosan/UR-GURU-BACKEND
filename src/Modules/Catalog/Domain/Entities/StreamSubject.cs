namespace URGuru.Modules.Catalog.Domain.Entities;

public sealed class StreamSubject
{
    public Guid StreamSubjectId { get; set; }
    public Guid? StreamId { get; set; }
    public Guid? SubjectId { get; set; }
    public bool? IsMandatory { get; set; }
    public bool? LaunchEnabled { get; set; }
}
