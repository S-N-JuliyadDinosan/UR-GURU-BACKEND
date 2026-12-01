namespace URGuru.Integrations.LiveClasses;

public sealed class LiveKitOptions
{
    public const string SectionName = "LiveKit";

    public string Url { get; set; } = "wss://ur-guru-dev-we56t21i.livekit.cloud";
    public string ApiKey { get; set; } = string.Empty;
    public string ApiSecret { get; set; } = string.Empty;
    public int TokenTtlMinutes { get; set; } = 10;
    public int WebhookClockSkewSeconds { get; set; } = 60;
    public int MaxWebhookBodyBytes { get; set; } = 262144;
    public int JoinBeforeStartMinutes { get; set; } = 15;
    public int JoinAfterEndMinutes { get; set; } = 15;
    public int RequestTimeoutSeconds { get; set; } = 10;
}
