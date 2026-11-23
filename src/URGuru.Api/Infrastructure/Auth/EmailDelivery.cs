using System.Net;
using System.Net.Mail;

namespace URGuru.Api.Infrastructure.Auth;

public interface IEmailDelivery
{
    Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken);
}

public sealed class SmtpEmailDelivery(IConfiguration configuration) : IEmailDelivery
{
    public async Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken)
    {
        var host = configuration["Email:Smtp:Host"];
        var from = configuration["Email:Smtp:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("SMTP host and From address are not configured.");
        var port = configuration.GetValue("Email:Smtp:Port", 587);
        using var smtp = new SmtpClient(host, port)
        {
            EnableSsl = configuration.GetValue("Email:Smtp:EnableSsl", true),
            DeliveryMethod = SmtpDeliveryMethod.Network
        };
        var user = configuration["Email:Smtp:User"];
        var password = configuration["Email:Smtp:Password"];
        if (!string.IsNullOrWhiteSpace(user))
            smtp.Credentials = new NetworkCredential(user, password);
        using var message = new MailMessage(from, recipient, subject, body);
        await smtp.SendMailAsync(message, cancellationToken);
    }
}
