namespace URGuru.Modules.Classes.Domain.Entities;

public sealed class Enrollment
{
    public Guid EnrollmentId { get; set; }
    public Guid? StudentId { get; set; }
    public Guid? BatchId { get; set; }
    public Guid? EntitlementId { get; set; }
    public string? Status { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? ActivatedAt { get; set; }
    public DateTime? AccessEndsAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancellationReasonCode { get; set; }
}
