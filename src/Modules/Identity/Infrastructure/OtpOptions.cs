namespace URGuru.Modules.Identity.Infrastructure;

public sealed class OtpOptions
{
    public const string SectionName = "Otp";
    public string Secret { get; set; } = string.Empty;
    public int ExpiryMinutes { get; set; } = 10;
    public int MaxFailedAttempts { get; set; } = 5;
    public int ResendCooldownSeconds { get; set; } = 60;
    public int MaxSendsPerHour { get; set; } = 5;
}
