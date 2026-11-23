namespace URGuru.Modules.Notifications.Domain.Entities;

public sealed class Notification
{
    public Guid NotificationId { get; set; }
    public Guid? UserId { get; set; }
    public string? EventCode { get; set; }
    public string? PayloadRef { get; set; }
    public string? Status { get; set; }
    public DateTime? CreatedAt { get; set; }
    public string? TemplateCode { get; set; }
    public string? MediumCode { get; set; }
    public DateTime? ReadAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
}
