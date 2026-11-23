namespace URGuru.Modules.Commerce.Domain;

public sealed class PricingPolicy
{
    public Guid Id { get; set; }
    public decimal HourlyRate { get; set; }
    public decimal CommissionPercentage { get; set; }
    public int MaximumBatchCapacity { get; set; } = 20;
    public DateTimeOffset EffectiveFromUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EffectiveToUtc { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid CreatedByAdminId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
