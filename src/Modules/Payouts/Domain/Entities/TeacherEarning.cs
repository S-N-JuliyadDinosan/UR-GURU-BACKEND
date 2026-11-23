namespace URGuru.Modules.Payouts.Domain.Entities;

public sealed class TeacherEarning
{
    public Guid EarningId { get; set; }
    public Guid? EnrollmentId { get; set; }
    public Guid? TeacherId { get; set; }
    public decimal? Gross { get; set; }
    public decimal? Commission { get; set; }
    public decimal? Net { get; set; }
    public string? Status { get; set; }
    public decimal? CommissionRate { get; set; }
    public decimal? GatewayFeeShare { get; set; }
    public string? Currency { get; set; }
    public DateTime? CalculatedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
}
