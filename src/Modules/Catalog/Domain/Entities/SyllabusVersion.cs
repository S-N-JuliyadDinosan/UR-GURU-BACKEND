namespace URGuru.Modules.Catalog.Domain.Entities;

public sealed class SyllabusVersion
{
    public Guid SyllabusId { get; set; }
    public Guid? SubjectId { get; set; }
    public string? VersionCode { get; set; }
    public int? EffectiveYear { get; set; }
    public string? ApprovalStatus { get; set; }
    public int? EffectiveUntilYear { get; set; }
    public bool? IsCurrent { get; set; }
    public DateTime? PublishedAt { get; set; }
}
