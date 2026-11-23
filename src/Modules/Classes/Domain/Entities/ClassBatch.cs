namespace URGuru.Modules.Classes.Domain.Entities;

public sealed class ClassBatch
{
    public Guid BatchId { get; set; }
    public Guid? ClassId { get; set; }
    public int? Capacity { get; set; }
    public decimal? PriceAmount { get; set; }
    public string? Currency { get; set; }
    public string? Status { get; set; }
    public DateTime? EnrollmentOpensAt { get; set; }
    public DateTime? EnrollmentClosesAt { get; set; }
    public string? Timezone { get; set; }
    public int? TrialCapacity { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
