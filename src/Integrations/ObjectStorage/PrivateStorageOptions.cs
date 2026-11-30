namespace URGuru.Integrations.ObjectStorage;

public sealed class PrivateStorageOptions
{
    public const string SectionName = "PrivateStorage";

    public string Provider { get; set; } = "Local";
    public string LocalStoragePath { get; set; } = "App_Data/PrivateStorage";
    public long MaxFileSizeBytes { get; set; } = 5 * 1024 * 1024; // 5 MB default
    public string[] AllowedExtensions { get; set; } = [".pdf", ".jpg", ".jpeg", ".png", ".pptx"];
}
