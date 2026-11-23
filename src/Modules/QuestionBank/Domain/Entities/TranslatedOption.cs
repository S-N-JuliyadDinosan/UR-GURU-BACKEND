namespace URGuru.Modules.QuestionBank.Domain.Entities;

public sealed class TranslatedOption
{
    public Guid TranslatedOptionId { get; set; }
    public Guid? TranslationId { get; set; }
    public Guid? CanonicalOptionId { get; set; }
    public short? DisplayOrder { get; set; }
    public string? TextRef { get; set; }
    public string? ContentFormat { get; set; }
    public string? MathMarkupRef { get; set; }
    public DateTime? CreatedAt { get; set; }
}
