using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.LiveClasses;
using Xunit;

namespace URGuru.UnitTests;

public sealed class LiveKitAdapterTests
{
    private const string TestKey = "API_TEST_KEY_123";
    private const string TestSecret = "TEST_SECRET_VALUE_AT_LEAST_32_CHARS_LONG!";

    private static LiveKitProvider CreateProvider(HttpMessageHandler? handler = null, TimeProvider? clock = null)
    {
        var client = handler is null ? new HttpClient() : new HttpClient(handler);
        var options = Options.Create(new LiveKitOptions
        {
            Url = "wss://ur-guru-dev-we56t21i.livekit.cloud",
            ApiKey = TestKey,
            ApiSecret = TestSecret,
            TokenTtlMinutes = 10,
            WebhookClockSkewSeconds = 60,
            RequestTimeoutSeconds = 5
        });
        return new LiveKitProvider(client, options, clock ?? TimeProvider.System, NullLogger<LiveKitProvider>.Instance);
    }

    [Fact]
    public void CreateJoinToken_embeds_explicit_grants_and_no_recording()
    {
        var provider = CreateProvider();
        var result = provider.CreateJoinToken(new LiveJoinTokenRequest(
            RoomName: "urguru-session-1234",
            ParticipantIdentity: "s_abcd",
            ParticipantRoleLabel: "Student",
            CanPublish: true,
            CanSubscribe: true,
            CanPublishSources: ["camera", "microphone"]));

        Assert.False(string.IsNullOrWhiteSpace(result.Token));
        var parts = result.Token.Split('.');
        Assert.Equal(3, parts.Length);

        var payloadJson = Encoding.UTF8.GetString(LiveKitJwtHelper.Base64UrlDecode(parts[1]));
        using var doc = JsonDocument.Parse(payloadJson);
        var root = doc.RootElement;
        Assert.Equal(TestKey, root.GetProperty("iss").GetString());
        Assert.Equal("s_abcd", root.GetProperty("sub").GetString());
        Assert.Equal("Student", root.GetProperty("name").GetString());

        var video = root.GetProperty("video");
        Assert.Equal("urguru-session-1234", video.GetProperty("room").GetString());
        Assert.True(video.GetProperty("roomJoin").GetBoolean());
        Assert.True(video.GetProperty("canPublishData").GetBoolean());
        Assert.False(video.GetProperty("roomRecord").GetBoolean());
        Assert.False(video.GetProperty("roomAdmin").GetBoolean());

        var namedResult = provider.CreateJoinToken(new LiveJoinTokenRequest(
            RoomName: "urguru-session-1234",
            ParticipantIdentity: "t_jackyy",
            ParticipantRoleLabel: "Teacher",
            CanPublish: true,
            CanSubscribe: true,
            CanPublishSources: ["camera", "microphone", "screen_share"],
            ParticipantName: "Jackyy"));
        var namedPayloadJson = Encoding.UTF8.GetString(LiveKitJwtHelper.Base64UrlDecode(namedResult.Token.Split('.')[1]));
        using var namedDoc = JsonDocument.Parse(namedPayloadJson);
        Assert.Equal("Jackyy", namedDoc.RootElement.GetProperty("name").GetString());
        Assert.True(video.GetProperty("canPublish").GetBoolean());
        Assert.True(video.GetProperty("canSubscribe").GetBoolean());

        var sources = video.GetProperty("canPublishSources").EnumerateArray().Select(x => x.GetString()!).ToArray();
        Assert.Equal(["camera", "microphone"], sources);
    }

    [Fact]
    public void VerifyAndParseWebhook_validates_signature_and_sha256_raw_body()
    {
        var provider = CreateProvider();
        var rawBody = """{"id":"EV_100","event":"participant_joined","createdAt":1764400000,"room":{"sid":"RM_1","name":"urguru-session-1"},"participant":{"sid":"PA_1","identity":"s_1"}}""";
        var shaBase64 = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(rawBody)));
        var jwt = CreateSignedWebhookJwt(TestKey, TestSecret, shaBase64, DateTimeOffset.UtcNow);

        var valid = provider.VerifyAndParseWebhook(rawBody, $"Bearer {jwt}");
        Assert.True(valid.IsValid);
        Assert.NotNull(valid.Payload);
        Assert.Equal("EV_100", valid.Payload!.EventId);
        Assert.Equal("participant_joined", valid.Payload.EventType);
        Assert.Equal("urguru-session-1", valid.Payload.RoomName);
        Assert.Equal("s_1", valid.Payload.ParticipantIdentity);

        var tampered = provider.VerifyAndParseWebhook(rawBody + " ", $"Bearer {jwt}");
        Assert.False(tampered.IsValid);

        var missingAuth = provider.VerifyAndParseWebhook(rawBody, null);
        Assert.False(missingAuth.IsValid);
    }

    [Fact]
    public async Task Twirp_calls_retry_once_on_transient_500_and_handle_not_found_on_delete()
    {
        var calls = 0;
        var handler = new StubHandler(req =>
        {
            calls++;
            if (req.RequestUri!.AbsolutePath.EndsWith("CreateRoom", StringComparison.Ordinal) && calls == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }
            if (req.RequestUri.AbsolutePath.EndsWith("DeleteRoom", StringComparison.Ordinal))
            {
                var token = Assert.IsType<string>(req.Headers.Authorization?.Parameter);
                using var claims = JsonDocument.Parse(LiveKitJwtHelper.Base64UrlDecode(token.Split('.')[1]));
                Assert.True(claims.RootElement.GetProperty("video").GetProperty("roomCreate").GetBoolean());
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
        });

        var provider = CreateProvider(handler);
        await provider.EnsureRoomAsync("urguru-session-1");
        Assert.Equal(2, calls);

        await provider.DeleteRoomAsync("urguru-session-1");
        Assert.Equal(3, calls);
    }

    private static string CreateSignedWebhookJwt(string apiKey, string secret, string sha256, DateTimeOffset nowUtc)
    {
        var header = LiveKitJwtHelper.Base64UrlEncode(Encoding.UTF8.GetBytes("""{"alg":"HS256","typ":"JWT"}"""));
        var payloadObj = new
        {
            iss = apiKey,
            nbf = nowUtc.AddMinutes(-1).ToUnixTimeSeconds(),
            exp = nowUtc.AddMinutes(5).ToUnixTimeSeconds(),
            sha256
        };
        var payload = LiveKitJwtHelper.Base64UrlEncode(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payloadObj)));
        var signingInput = $"{header}.{payload}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var sig = LiveKitJwtHelper.Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(signingInput)));
        return $"{signingInput}.{sig}";
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
