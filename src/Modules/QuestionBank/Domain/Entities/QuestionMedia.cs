namespace URGuru.Modules.QuestionBank.Domain.Entities;

public sealed class QuestionMedia
{
    public Guid QuestionMediaId { get; set; }
    public Guid? TranslationId { get; set; }
    public Guid? MediaAssetId { get; set; }
    public short? DisplayOrder { get; set; }
    public string? AltTextRef { get; set; }
    public string? CaptionRef { get; set; }
    public string? MediaRole { get; set; }
}
