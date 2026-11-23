namespace URGuru.Modules.Catalog.Domain.Entities;

public sealed class Subject
{
    public Guid SubjectId { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public bool? IsActive { get; set; }
}
