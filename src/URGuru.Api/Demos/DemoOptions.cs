namespace URGuru.Api.Demos;

public sealed class DemoOptions
{
    public const string SectionName = "DemoVideos";
    public long MaxFileSizeBytes { get; set; } = 250 * 1024 * 1024;
    public int UploadExpiryMinutes { get; set; } = 30;
    public int PlaybackExpirySeconds { get; set; } = 60;
    public string[] AllowedContentTypes { get; set; } = ["video/mp4"];
}
