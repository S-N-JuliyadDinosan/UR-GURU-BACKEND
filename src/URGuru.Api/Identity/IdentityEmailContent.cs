using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;

namespace URGuru.Api.Identity;

public static class IdentityEmailContent
{
    public const string VerificationSubject = "Your UR GURU verification code";
    private const string LogoResourceName = "URGuru.Api.Identity.ur-guru-logo.png";
    private const string LogoContentId = "ur-guru-logo";

    public static MailMessage BuildVerificationMessage(string fromAddress, string toAddress, string code, bool isDevelopmentMailbox)
    {
        var prefix = isDevelopmentMailbox
            ? "DEVELOPMENT ONLY - this message was not delivered to an email provider.\n\n"
            : string.Empty;

        var plainText =
            $"{prefix}WELCOME TO UR GURU\n\n" +
            "Verify your email\n\n" +
            "Enter the code below to confirm your email address and continue your UR GURU journey.\n\n" +
            $"Verification code: {code}\n\n" +
            "This code expires in 10 minutes.\n" +
            "Never share this code with anyone.\n\n" +
            "If you didn't request this, you can safely ignore this email.\n\n" +
            "UR GURU • Learning starts here";

        var html = BuildVerificationHtml(code, isDevelopmentMailbox, useCidLogo: true);

        var message = new MailMessage(new MailAddress(fromAddress), new MailAddress(toAddress))
        {
            Subject = VerificationSubject,
            Body = plainText,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };

        var plainView = AlternateView.CreateAlternateViewFromString(plainText, Encoding.UTF8, MediaTypeNames.Text.Plain);
        plainView.TransferEncoding = TransferEncoding.SevenBit;
        var htmlView = AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, MediaTypeNames.Text.Html);

        var logoStream = typeof(IdentityEmailContent).Assembly.GetManifestResourceStream(LogoResourceName);
        if (logoStream is not null)
        {
            var logoResource = new LinkedResource(logoStream, "image/png")
            {
                ContentId = LogoContentId,
                TransferEncoding = TransferEncoding.Base64
            };
            htmlView.LinkedResources.Add(logoResource);
        }

        message.AlternateViews.Add(plainView);
        message.AlternateViews.Add(htmlView);
        return message;
    }

    public static string BuildVerificationHtml(string code, bool isDevelopmentMailbox, bool useCidLogo = true)
    {
        var encodedCode = WebUtility.HtmlEncode(code);
        var devBanner = isDevelopmentMailbox
            ? """
              <tr>
                <td style="background-color:#FFF7ED;border-bottom:1px solid #FDBA74;padding:10px 24px;text-align:center;font-family:'Segoe UI',Arial,Helvetica,sans-serif;font-size:12px;line-height:1.4;color:#9A3412;">
                  <strong>DEVELOPMENT ONLY</strong> &mdash; this message was not delivered to an email provider.
                </td>
              </tr>
              """
            : string.Empty;

        var logoSrc = useCidLogo ? $"cid:{LogoContentId}" : "ur-guru-logo.png";

        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1.0" />
              <title>{{VerificationSubject}}</title>
              <style type="text/css">
                @media only screen and (min-width: 480px) {
                  .verification-heading { font-size: 40px !important; }
                  .verification-code { font-size: 46px !important; letter-spacing: 8px !important; }
                }
              </style>
            </head>
            <body style="margin:0;padding:0;background-color:#DBEBFF;color:#10285C;font-family:Arial,Helvetica,sans-serif;-webkit-text-size-adjust:100%;-ms-text-size-adjust:100%;">
              <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="background-color:#DBEBFF;">
                <tr>
                  <td align="center" style="padding:24px 10px 30px 10px;">
                    <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="max-width:580px;background-color:#FFFFFF;border:1px solid #D0DFF3;border-radius:18px;overflow:hidden;">
                      {{devBanner}}
                      <tr>
                        <td height="48" align="center" style="height:48px;background-color:#0866D9;background-image:linear-gradient(115deg,#0645AC 0%,#0586ED 75%,#22B8F0 100%);border-bottom:4px solid #E5B847;border-radius:18px 18px 54% 12%;font-size:0;line-height:0;">&nbsp;</td>
                      </tr>
                      <tr>
                        <td align="center" style="padding:24px 20px 0 20px;background-color:#FFFFFF;">
                          <img src="{{logoSrc}}" alt="UR GURU" width="132" height="132" style="display:block;width:132px;height:132px;max-width:100%;margin:0 auto;border:0;outline:none;text-decoration:none;color:#103B96;font-size:20px;font-weight:700;" />
                        </td>
                      </tr>
                      <tr>
                        <td align="center" style="padding:12px 20px 0 20px;font-family:Arial,Helvetica,sans-serif;font-size:14px;line-height:1.4;font-weight:700;letter-spacing:3px;color:#10285C;">
                          WELCOME TO UR GURU
                        </td>
                      </tr>
                      <tr>
                        <td style="padding:24px 24px 36px 24px;">
                          <h1 class="verification-heading" style="margin:0 0 14px 0;font-family:Arial,Helvetica,sans-serif;font-size:32px;line-height:1.18;font-weight:700;color:#071D51;text-align:center;">
                            Verify your email
                          </h1>
                          <p style="margin:0 0 28px 0;font-family:Arial,Helvetica,sans-serif;font-size:17px;line-height:1.55;color:#40506C;text-align:center;">
                            Hi there, enter the code below to confirm your email address and continue your UR GURU journey.
                          </p>
                          <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="margin:0 0 22px 0;">
                            <tr>
                              <td align="center" style="background-color:#09265D;background-image:linear-gradient(110deg,#061B4B,#0A3A93);border:3px solid #E5B847;border-radius:20px;padding:21px 8px;">
                                <span class="verification-code" style="font-family:'Courier New',Courier,monospace;font-size:34px;line-height:1.2;font-weight:700;letter-spacing:5px;color:#FFFFFF;display:inline-block;white-space:nowrap;">{{encodedCode}}</span>
                              </td>
                            </tr>
                          </table>
                          <p style="margin:0 0 20px 0;font-family:Arial,Helvetica,sans-serif;font-size:16px;line-height:1.5;color:#10285C;font-weight:600;text-align:center;">
                            This code expires in <strong>10 minutes.</strong>
                          </p>
                          <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="margin:0 0 24px 0;">
                            <tr>
                              <td align="center" style="background-color:#FFF5D8;border-radius:14px;padding:15px 12px;font-family:Arial,Helvetica,sans-serif;font-size:15px;line-height:1.5;color:#10285C;font-weight:700;">
                                Never share this code with anyone.
                              </td>
                            </tr>
                          </table>
                          <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="margin:0 0 20px 0;">
                            <tr><td height="1" style="height:1px;background-color:#D7E1EF;font-size:0;line-height:0;">&nbsp;</td></tr>
                          </table>
                          <p style="margin:0;font-family:Arial,Helvetica,sans-serif;font-size:14px;line-height:1.5;color:#64748B;text-align:center;">
                            If you didn&rsquo;t request this, you can safely ignore this email.
                          </p>
                        </td>
                      </tr>
                      <tr>
                        <td align="center" style="background-color:#0D4DB9;background-image:linear-gradient(100deg,#0759CC,#0C2C75);border-top:4px solid #E5B847;border-radius:54% 12% 18px 18px;padding:25px 18px;font-family:Arial,Helvetica,sans-serif;font-size:15px;line-height:1.4;color:#FFFFFF;">
                          <strong>UR GURU</strong> <span style="color:#F6C857;">&bull;</span> Learning starts here
                        </td>
                      </tr>
                    </table>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;
    }
}
