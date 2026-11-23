namespace URGuru.Modules.Identity.Domain.Entities;

public sealed class Role
{
    public Guid RoleId { get; set; }
    public string? Code { get; set; }
    public string? Description { get; set; }
    public bool? IsActive { get; set; }
}
