namespace URGuru.Modules.Catalog.Domain.Entities;

public sealed class Stream
{
    public Guid StreamId { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public bool? LaunchEnabled { get; set; }
    public string? Description { get; set; }
    public int? SortOrder { get; set; }
    public bool? IsActive { get; set; }
}
