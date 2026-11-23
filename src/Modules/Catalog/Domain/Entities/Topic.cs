namespace URGuru.Modules.Catalog.Domain.Entities;

public sealed class Topic
{
    public Guid TopicId { get; set; }
    public Guid? SyllabusId { get; set; }
    public Guid? ParentTopicId { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public int? SortOrder { get; set; }
    public bool? IsActive { get; set; }
}
