using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using URGuru.Integrations.Abstractions;
using URGuru.Api.Identity;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class IdentityEmailTests
{
    [Fact]
    public void Explicit_development_mailbox_overrides_enabled_smtp()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("AdminBootstrap:SkipStartupBootstrap", "true");
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["IdentityEmail:Enabled"] = "true",
                    ["IdentityEmail:UseDevelopmentMailbox"] = "true",
                    ["IdentityEmail:Host"] = "",
                    ["IdentityEmail:FromAddress"] = "noreply@your-verified-domain.com",
                    ["IdentityEmail:Password"] = ""
                }));
        });
        using var client = factory.CreateClient();
        Assert.IsType<DevelopmentEmailSender>(factory.Services.GetRequiredService<IEmailNotificationSender>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Smtp_delivers_verification_and_reset_tokens(bool reset)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var received = Receive(listener, timeout.Token);
        var sender = new SmtpIdentityEmailSender(Options.Create(new IdentityEmailOptions
        {
            Enabled = true, Host = "127.0.0.1", Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            EnableSsl = false, FromAddress = "noreply@example.test"
        }));
        const string token = "verification+token/with=specials";
        if (reset) await sender.SendPasswordResetAsync("student@example.test", token, timeout.Token);
        else await sender.SendVerificationAsync("student@example.test", token, timeout.Token);
        var body = await received;
        Assert.Contains(token, DecodeBody(body));
        Assert.Contains("student@example.test", body);
        Assert.Contains(reset ? "Reset your UR GURU password" : "Your UR GURU verification code", body);
    }

    [Fact]
    public async Task Disabled_sender_does_not_send()
    {
        var sender = new SmtpIdentityEmailSender(Options.Create(new IdentityEmailOptions()));
        Assert.False(sender.IsAvailable);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.SendVerificationAsync("student@example.test", "token", CancellationToken.None));
    }

    [Fact]
    public async Task Development_mock_saves_mail_and_refuses_production()
    {
        var root = Path.Combine(Path.GetTempPath(), "URGuru_EmailTests_" + Guid.NewGuid().ToString("N"));
        var environment = new TestEnvironment { ContentRootPath = root, EnvironmentName = "Production" };
        Assert.Throws<InvalidOperationException>(() => new DevelopmentEmailSender(environment));
        environment.EnvironmentName = "Development";
        try
        {
            var sender = new DevelopmentEmailSender(environment);
            await sender.SendVerificationAsync("test@example.test", "test-token", CancellationToken.None);
            var file = Assert.Single(Directory.GetFiles(Path.Combine(root, "artifacts", "identity-email"), "*.eml"));
            var message = await File.ReadAllTextAsync(file);
            Assert.Contains("test-token", DecodeBody(message));
            Assert.Contains("test@example.test", message);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Verification_email_includes_required_copy_leading_zero_escaping_and_logo_fallback()
    {
        using var prodMessage = IdentityEmailContent.BuildVerificationMessage(
            "noreply@example.test", "student@example.test", "004219", isDevelopmentMailbox: false);
        Assert.Equal("Your UR GURU verification code", prodMessage.Subject);
        Assert.Equal(2, prodMessage.AlternateViews.Count);

        using var plainReader = new StreamReader(prodMessage.AlternateViews[0].ContentStream);
        var plain = plainReader.ReadToEnd();
        Assert.Contains("WELCOME TO UR GURU", plain);
        Assert.Contains("Verify your email", plain);
        Assert.Contains("004219", plain);
        Assert.Contains("This code expires in 10 minutes.", plain);
        Assert.Contains("Never share this code with anyone.", plain);
        Assert.DoesNotContain("DEVELOPMENT ONLY", plain);

        using var htmlReader = new StreamReader(prodMessage.AlternateViews[1].ContentStream);
        var html = htmlReader.ReadToEnd();
        Assert.Contains("004219", html);
        Assert.Contains("cid:ur-guru-logo", html);
        Assert.Contains("alt=\"UR GURU\"", html);
        Assert.Contains("This code expires in 10 minutes.", html);
        Assert.Contains("Never share this code with anyone.", html);
        Assert.DoesNotContain("DEVELOPMENT ONLY", html);

        var escapedHtml = IdentityEmailContent.BuildVerificationHtml("<script>001</script>", isDevelopmentMailbox: true);
        Assert.Contains("&lt;script&gt;001&lt;/script&gt;", escapedHtml);
        Assert.DoesNotContain("<script>001</script>", escapedHtml);
        Assert.Contains("DEVELOPMENT ONLY", escapedHtml);
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "URGuru.Api";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData("\r\n", "7bit")]
    [InlineData("\n", "7bit")]
    [InlineData("\r\n", "base64")]
    [InlineData("\n", "base64")]
    [InlineData("\r\n", "quoted-printable")]
    [InlineData("\n", "quoted-printable")]
    public void Mime_decoder_handles_windows_and_linux_newlines(string newline, string encoding)
    {
        const string token = "verification+token/with=specials";
        var body = encoding switch
        {
            "base64" => Convert.ToBase64String(Encoding.UTF8.GetBytes(token)),
            "quoted-printable" => "verification+token/with=3D" + "=" + newline + "specials",
            _ => token
        };
        var message = "Content-Transfer-Encoding: " + encoding + newline + newline + body;
        Assert.Equal(token, DecodeBody(message));
    }

    private static string DecodeBody(string message)
    {
        // SMTP and pickup-directory messages may use different line endings and transfer encodings.
        message = message.Replace("\r\n", "\n");
        var separator = message.IndexOf("\n\n", StringComparison.Ordinal);
        Assert.True(separator >= 0);
        var headers = message[..separator];
        var body = message[(separator + 2)..];
        var boundary = System.Text.RegularExpressions.Regex.Match(headers,
            "boundary=\\\"?([^\\\";\\s]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (headers.Contains("multipart/", StringComparison.OrdinalIgnoreCase) && boundary.Success)
        {
            foreach (var part in body.Split("--" + boundary.Groups[1].Value, StringSplitOptions.None))
            {
                if (part.Contains("Content-Type: text/plain", StringComparison.OrdinalIgnoreCase))
                    return DecodeBody(part.TrimStart('\n'));
            }
            throw new Xunit.Sdk.XunitException("Multipart message has no text/plain part.");
        }
        if (headers.Contains("Content-Transfer-Encoding: base64", StringComparison.OrdinalIgnoreCase))
            return Encoding.UTF8.GetString(Convert.FromBase64String(body.Trim()));
        if (headers.Contains("Content-Transfer-Encoding: quoted-printable", StringComparison.OrdinalIgnoreCase))
            return System.Text.RegularExpressions.Regex.Replace(body.Replace("=\n", ""), "=([0-9A-Fa-f]{2})",
                match => ((char)Convert.ToByte(match.Groups[1].Value, 16)).ToString());
        return body;
    }

    private static async Task<string> Receive(TcpListener listener, CancellationToken ct)
    {
        using var socket = await listener.AcceptTcpClientAsync(ct);
        await using var stream = socket.GetStream();
        using var reader = new StreamReader(stream);
        await using var writer = new StreamWriter(stream) { AutoFlush = true, NewLine = "\r\n" };
        await writer.WriteLineAsync("220 localhost test SMTP");
        var body = new StringBuilder();
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (line == "DATA")
            {
                await writer.WriteLineAsync("354 Send message");
                // SMTP/MIME uses CRLF regardless of the test runner's operating system.
                while (await reader.ReadLineAsync(ct) is { } data && data != ".") body.Append(data).Append("\r\n");
                await writer.WriteLineAsync("250 Accepted");
                return body.ToString();
            }
            await writer.WriteLineAsync("250 OK");
        }
        throw new IOException("SMTP connection closed before DATA.");
    }
}
