namespace URGuru.Modules.Media.Domain.Entities;

public sealed class ExplanationVideo
{
    public Guid ExplanationVideoId { get; set; }
    public Guid? TranslationId { get; set; }
    public Guid? MediaAssetId { get; set; }
    public Guid? SubmittedByTeacherId { get; set; }
    public string? MediumCode { get; set; }
    public string? ReviewStatus { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string? SpokenLanguageCode { get; set; }
    public string? SubtitleAssetRef { get; set; }
    public string? RightsStatus { get; set; }
}
