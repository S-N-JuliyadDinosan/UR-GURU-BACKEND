namespace URGuru.Modules.Classes.Domain.Entities;

public sealed class Attendance
{
    public Guid AttendanceId { get; set; }
    public Guid? SessionId { get; set; }
    public Guid? StudentId { get; set; }
    public DateTime? JoinedAt { get; set; }
    public DateTime? LeftAt { get; set; }
    public string? Status { get; set; }
    public string? AttendanceSource { get; set; }
    public Guid? CorrectedByUserId { get; set; }
    public string? CorrectionReason { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
