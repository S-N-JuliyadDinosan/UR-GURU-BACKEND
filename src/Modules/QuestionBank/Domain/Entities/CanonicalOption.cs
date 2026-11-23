namespace URGuru.Modules.QuestionBank.Domain.Entities;

public sealed class CanonicalOption
{
    public Guid CanonicalOptionId { get; set; }
    public Guid? QuestionId { get; set; }
    public string? OptionKey { get; set; }
    public bool? IsActive { get; set; }
    public DateTime? CreatedAt { get; set; }
}
