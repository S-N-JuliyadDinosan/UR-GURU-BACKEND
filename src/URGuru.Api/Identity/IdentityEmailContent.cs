using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;

namespace URGuru.Api.Identity;

internal static class IdentityEmailContent
{
    public static MailMessage BuildVerificationMessage(string fromAddress, string toAddress, string code, bool isDevelopmentMailbox)
    {
        var prefix = isDevelopmentMailbox
            ? "DEVELOPMENT ONLY - this message was not delivered to an email provider.\n\n"
            : string.Empty;

        var plainText =
            $"{prefix}Your UR GURU verification code is: {code}\n\n" +
            "Enter this 6-digit code in the UR GURU verification form to confirm your email address.\n" +
            "This code expires in 10 minutes.\n\n" +
            "If you did not request this, ignore this email.";

        var encodedCode = WebUtility.HtmlEncode(code);
        var encodedAddress = WebUtility.HtmlEncode(toAddress);
        var devBanner = isDevelopmentMailbox
            ? "<p style=\"color:#9a3412;font-size:12px;margin:0 0 16px;\"><strong>DEVELOPMENT ONLY</strong> &mdash; this message was not delivered to an email provider.</p>"
            : string.Empty;

        var html = $"""
            <!DOCTYPE html>
            <html lang="en">
            <head><meta charset="utf-8" /><title>Verify your UR GURU email</title></head>
            <body style="font-family:Arial,Helvetica,sans-serif;background-color:#f8fafc;color:#0f172a;margin:0;padding:24px;">
              <div style="max-width:480px;margin:0 auto;background:#ffffff;border:1px solid #e2e8f0;border-radius:8px;padding:24px;">
                {devBanner}
                <h1 style="font-size:20px;margin:0 0 12px;">Verify your UR GURU email</h1>
                <p style="font-size:14px;line-height:1.5;margin:0 0 16px;">Use the 6-digit verification code below to confirm <strong>{encodedAddress}</strong>:</p>
                <div style="font-size:32px;font-weight:700;letter-spacing:6px;text-align:center;background:#f1f5f9;border-radius:6px;padding:16px;margin:0 0 16px;">{encodedCode}</div>
                <p style="font-size:14px;line-height:1.5;margin:0 0 12px;">This code is valid for <strong>10 minutes</strong>.</p>
                <p style="font-size:12px;color:#64748b;line-height:1.5;margin:0;">If you did not request this, ignore this email.</p>
              </div>
            </body>
            </html>
            """;

        var message = new MailMessage(new MailAddress(fromAddress), new MailAddress(toAddress))
        {
            Subject = "Verify your UR GURU email",
            Body = plainText,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(plainText, Encoding.UTF8, MediaTypeNames.Text.Plain));
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, MediaTypeNames.Text.Html));
        return message;
    }
}
