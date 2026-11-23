namespace URGuru.Integrations.ExamMunnodi;

public sealed class ExamMunnodiOptions
{
    public const string SectionName = "ExamMunnodi";

    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 15;
}
