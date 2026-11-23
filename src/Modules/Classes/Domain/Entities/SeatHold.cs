namespace URGuru.Modules.Classes.Domain.Entities;

public sealed class SeatHold
{
    public Guid SeatHoldId { get; set; }
    public Guid? StudentId { get; set; }
    public Guid? BatchId { get; set; }
    public Guid? OrderId { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string? Status { get; set; }
    public DateTime? HeldAt { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public string? HoldReasonCode { get; set; }
}
