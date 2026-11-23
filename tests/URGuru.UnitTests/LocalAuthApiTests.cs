using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Buffers.Binary;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using URGuru.Api.Infrastructure.Auth;
using URGuru.Modules.Identity.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Infrastructure.Persistence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class LocalAuthApiTests
{
    [Fact]
    public async Task StudentRegistrationVerificationLoginRefreshAndLogout()
    {
        var database = "local-auth-" + Guid.NewGuid();
        var email = new CapturingEmailDelivery();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Email:Smtp:Host"] = "test.smtp",
                    ["Email:Smtp:From"] = "no-reply@example.test"
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ProfilesDbContext>>();
                services.RemoveAll<DbContextOptions<IdentityDbContext>>();
                services.RemoveAll<DbContextOptions<ProfilesDbContext>>();
                services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database));
                services.AddDbContext<ProfilesDbContext>(o => o.UseInMemoryDatabase(database));
                services.RemoveAll<IEmailDelivery>();
                services.AddSingleton<IEmailDelivery>(email);
                services.RemoveAll<IDataProtectionProvider>();
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            });
        });
        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            identity.Role.Add(new() { RoleId = Guid.NewGuid(), Code = "Student", IsActive = true });
            await identity.SaveChangesAsync();
        }
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        var register = await client.PostAsJsonAsync("/api/v1/auth/register/student",
            new { email = "student@example.test", password = "a long test password 123", displayName = "Student" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var loginRequest = new { email = "student@example.test", password = "a long test password 123", deviceLabel = "Test" };
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/v1/auth/login", loginRequest)).StatusCode);

        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/email/verification/send",
                new { email = "student@example.test" })).StatusCode);
        var code = Regex.Match(email.LastBody ?? "", @"\b\d{6}\b").Value;
        Assert.Matches(@"^\d{6}$", code);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/email/verification/confirm",
                new { email = "student@example.test", code })).StatusCode);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", loginRequest);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var loginJson = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var access = loginJson.RootElement.GetProperty("accessToken").GetString();
        var refresh = loginJson.RootElement.GetProperty("refreshToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/students/me")).StatusCode);

        var renewed = await client.PostAsJsonAsync("/api/v1/auth/token/refresh", new { refreshToken = refresh });
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        using var renewedJson = JsonDocument.Parse(await renewed.Content.ReadAsStringAsync());
        var latestRefresh = renewedJson.RootElement.GetProperty("refreshToken").GetString();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/token/refresh",
                new { refreshToken = latestRefresh })).StatusCode);

        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/password/forgot",
                new { email = "unknown@example.test" })).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync("/api/v1/auth/password/forgot",
                new { email = "student@example.test" })).StatusCode);
        var resetCode = Regex.Match(email.LastBody ?? "", @"\b\d{6}\b").Value;
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/v1/auth/password/reset",
                new { email = "student@example.test", code = resetCode,
                    newPassword = "a different long password 456" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/login", loginRequest)).StatusCode);
        var newLogin = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "student@example.test", password = "a different long password 456" });
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        using var newLoginJson = JsonDocument.Parse(await newLogin.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            newLoginJson.RootElement.GetProperty("accessToken").GetString());
        var setup = await client.PostAsync("/api/v1/auth/mfa/setup", null);
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        using var setupJson = JsonDocument.Parse(await setup.Content.ReadAsStringAsync());
        var secret = setupJson.RootElement.GetProperty("secret").GetString()!;
        var totp = CurrentTotp(secret);
        var confirmMfa = await client.PostAsJsonAsync("/api/v1/auth/mfa/confirm", new { code = totp });
        Assert.Equal(HttpStatusCode.OK, confirmMfa.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "student@example.test", password = "a different long password 456" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "student@example.test", password = "a different long password 456", mfaCode = totp })).StatusCode);
    }

    private sealed class CapturingEmailDelivery : IEmailDelivery
    {
        public string? LastBody { get; private set; }

        public Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken)
        {
            LastBody = body;
            return Task.CompletedTask;
        }
    }

    private static string CurrentTotp(string base32)
    {
        var bytes = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var character in base32)
        {
            buffer = (buffer << 5) | "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(character);
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var hash = HMACSHA1.HashData(bytes.ToArray(), counter);
        var offset = hash[^1] & 15;
        var value = ((hash[offset] & 0x7f) << 24) | hash[offset + 1] << 16 |
            hash[offset + 2] << 8 | hash[offset + 3];
        return (value % 1_000_000).ToString("D6");
    }
}
