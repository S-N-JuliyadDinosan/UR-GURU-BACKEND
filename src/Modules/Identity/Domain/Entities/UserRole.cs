namespace URGuru.Modules.Identity.Domain.Entities;

public sealed class UserRole
{
    public Guid UserRoleId { get; set; }
    public Guid? UserId { get; set; }
    public Guid? RoleId { get; set; }
    public DateTime? AssignedAt { get; set; }
    public Guid? AssignedByUserId { get; set; }
    public DateTime? RevokedAt { get; set; }
}
