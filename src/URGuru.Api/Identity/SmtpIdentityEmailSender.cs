using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;
using URGuru.Integrations.Abstractions;

namespace URGuru.Api.Identity;

public sealed class IdentityEmailOptions
{
    public bool Enabled { get; set; }
    public bool UseDevelopmentMailbox { get; set; }
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 15;
}

public sealed class SmtpIdentityEmailSender(IOptions<IdentityEmailOptions> options) : IEmailNotificationSender
{
    public bool IsAvailable => options.Value.Enabled;

    public async Task SendVerificationAsync(string email, string token, CancellationToken cancellationToken)
    {
        if (!IsAvailable) throw new InvalidOperationException("Identity email delivery is disabled.");
        var settings = options.Value;
        using var message = IdentityEmailContent.BuildVerificationMessage(settings.FromAddress, email, token, isDevelopmentMailbox: false);
        await SendMessageAsync(message, settings, cancellationToken);
    }

    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken) =>
        Send(email, "Reset your UR GURU password", "password reset", token, cancellationToken);

    private async Task Send(string address, string subject, string purpose, string token, CancellationToken ct)
    {
        if (!IsAvailable) throw new InvalidOperationException("Identity email delivery is disabled.");
        var settings = options.Value;
        using var message = new MailMessage(new MailAddress(settings.FromAddress), new MailAddress(address))
        {
            Subject = subject,
            IsBodyHtml = false,
            Body = $"Use this token in the UR GURU {purpose} form for {address}:\n\n{token}\n\n" +
                   "Copy the complete token without changing it. Do not share it. " +
                   "If you did not request this, ignore this email."
        };
        await SendMessageAsync(message, settings, ct);
    }

    private static async Task SendMessageAsync(MailMessage message, IdentityEmailOptions settings, CancellationToken ct)
    {
        using var client = new SmtpClient(settings.Host, settings.Port)
        {
            EnableSsl = settings.EnableSsl,
            UseDefaultCredentials = false,
            Credentials = string.IsNullOrWhiteSpace(settings.Username) ? null :
                new NetworkCredential(settings.Username, settings.Password)
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        await client.SendMailAsync(message, timeout.Token);
    }
}
