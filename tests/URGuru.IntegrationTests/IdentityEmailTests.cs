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
        Assert.Contains(reset ? "Reset your UR GURU password" : "Verify your UR GURU email", body);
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
            Assert.Contains("Content-Transfer-Encoding: 7bit", message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("test-token", message);
            Assert.Contains("test-token", DecodeBody(message));
            Assert.Contains("test@example.test", message);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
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

    private static string DecodeBody(string message)
    {
        var separator = message.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        Assert.True(separator >= 0);
        var headers = message[..separator];
        var body = message[(separator + 4)..];
        if (headers.Contains("Content-Transfer-Encoding: base64", StringComparison.OrdinalIgnoreCase))
            return Encoding.UTF8.GetString(Convert.FromBase64String(body));
        if (headers.Contains("Content-Transfer-Encoding: quoted-printable", StringComparison.OrdinalIgnoreCase))
            return System.Text.RegularExpressions.Regex.Replace(body.Replace("=\r\n", ""), "=([0-9A-Fa-f]{2})",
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
                while (await reader.ReadLineAsync(ct) is { } data && data != ".") body.AppendLine(data);
                await writer.WriteLineAsync("250 Accepted");
                return body.ToString();
            }
            await writer.WriteLineAsync("250 OK");
        }
        throw new IOException("SMTP connection closed before DATA.");
    }
}
