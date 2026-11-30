using System.Net.Mail;
using URGuru.Integrations.Abstractions;

namespace URGuru.Api.Identity;

// Local-only mock transport: messages are saved as .eml files, never sent or logged.
public sealed class DevelopmentEmailSender : IEmailNotificationSender
{
    private readonly string _directory;
    private readonly string _linkBase;

    public DevelopmentEmailSender(IWebHostEnvironment environment, string passwordLinkBaseUrl = "http://localhost:4200/set-password")
    {
        _linkBase = passwordLinkBaseUrl;
        if (!environment.IsDevelopment())
            throw new InvalidOperationException("The mock email sender is restricted to Development.");
        _directory = Path.Combine(environment.ContentRootPath, "artifacts", "identity-email");
    }

    public bool IsAvailable => true;

    public Task SendVerificationAsync(string email, string token, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(_directory);
        using var message = IdentityEmailContent.BuildVerificationMessage(
            "noreply@your-verified-domain.com", email, token, isDevelopmentMailbox: true);
        using var client = new SmtpClient
        {
            DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
            PickupDirectoryLocation = _directory
        };
        client.Send(message);
        return Task.CompletedTask;
    }

    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken) =>
        Save(email, "Reset your UR GURU password", PasswordLinks.ResetBody(PasswordLinks.Build(_linkBase, email, token), token),
            cancellationToken);

    public Task SendAccountInvitationAsync(string email, string fullName, string role, string token,
        CancellationToken cancellationToken) =>
        Save(email, "Welcome to UR GURU - set your password",
            PasswordLinks.InvitationBody(PasswordLinks.Build(_linkBase, email, token), token, fullName, role), cancellationToken);

    public Task SendTeacherInterviewAsync(string email, DateTimeOffset scheduledAtUtc,
        string meetLink, CancellationToken cancellationToken) =>
        Save(email, "UR GURU teacher interview appointment",
            $"{scheduledAtUtc:yyyy-MM-dd HH:mm} UTC (display in Asia/Colombo time)\n{meetLink}", cancellationToken);

    public Task SendTeacherFinalDecisionAsync(string email, string decision, string reason,
        CancellationToken cancellationToken) =>
        Save(email, "UR GURU teacher application decision", $"{decision}\n{reason}", cancellationToken);

    private Task Save(string email, string subject, string token, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Directory.CreateDirectory(_directory);
        using var message = new MailMessage("noreply@your-verified-domain.com", email)
        {
            Subject = subject,
            Body = $"DEVELOPMENT ONLY - this message was not delivered to an email provider.\n\n{token}",
            BodyEncoding = System.Text.Encoding.UTF8,
            BodyTransferEncoding = System.Net.Mime.TransferEncoding.QuotedPrintable,
            IsBodyHtml = false
        };
        using var client = new SmtpClient
        {
            DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
            PickupDirectoryLocation = _directory
        };
        client.Send(message);
        return Task.CompletedTask;
    }
}
