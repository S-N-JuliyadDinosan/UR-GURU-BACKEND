using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace URGuru.Integrations.LiveClasses;

public static class LiveKitJwtHelper
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string CreateAccessToken(
        string apiKey,
        string apiSecret,
        string participantIdentity,
        string participantName,
        DateTimeOffset notBeforeUtc,
        DateTimeOffset expiresAtUtc,
        LiveKitVideoGrant videoGrant)
    {
        var headerJson = JsonSerializer.Serialize(new { alg = "HS256", typ = "JWT" }, JsonOptions);
        var payload = new LiveKitJwtPayload
        {
            Iss = apiKey,
            Sub = participantIdentity,
            Name = participantName,
            Nbf = notBeforeUtc.ToUnixTimeSeconds(),
            Exp = expiresAtUtc.ToUnixTimeSeconds(),
            Jti = Guid.NewGuid().ToString("N"),
            Video = videoGrant
        };
        var payloadJson = JsonSerializer.Serialize(payload, JsonOptions);

        var headerEncoded = Base64UrlEncode(Encoding.UTF8.GetBytes(headerJson));
        var payloadEncoded = Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));
        var signingInput = $"{headerEncoded}.{payloadEncoded}";

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(apiSecret));
        var signature = hmac.ComputeHash(Encoding.UTF8.GetBytes(signingInput));
        return $"{signingInput}.{Base64UrlEncode(signature)}";
    }

    public static string CreateRoomAdminToken(
        string apiKey,
        string apiSecret,
        string? roomName,
        bool roomCreate,
        bool roomList,
        bool roomAdmin,
        DateTimeOffset nowUtc,
        TimeSpan ttl)
    {
        var grant = new LiveKitVideoGrant
        {
            Room = roomName,
            RoomCreate = roomCreate ? true : null,
            RoomList = roomList ? true : null,
            RoomAdmin = roomAdmin ? true : null
        };
        return CreateAccessToken(apiKey, apiSecret, apiKey, "ur-guru-server", nowUtc, nowUtc.Add(ttl), grant);
    }

    public static bool VerifyWebhookToken(
        string jwtToken,
        string rawBody,
        string expectedApiKey,
        string apiSecret,
        DateTimeOffset nowUtc,
        TimeSpan clockSkew,
        out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(jwtToken))
        {
            error = "Missing webhook token.";
            return false;
        }

        var parts = jwtToken.Split('.');
        if (parts.Length != 3)
        {
            error = "Malformed webhook token.";
            return false;
        }

        byte[] headerBytes;
        byte[] payloadBytes;
        byte[] signatureBytes;
        try
        {
            headerBytes = Base64UrlDecode(parts[0]);
            payloadBytes = Base64UrlDecode(parts[1]);
            signatureBytes = Base64UrlDecode(parts[2]);
        }
        catch (FormatException)
        {
            error = "Invalid base64url encoding in webhook token.";
            return false;
        }

        using var headerDoc = JsonDocument.Parse(headerBytes);
        if (!headerDoc.RootElement.TryGetProperty("alg", out var algProp) ||
            !string.Equals(algProp.GetString(), "HS256", StringComparison.Ordinal))
        {
            error = "Unsupported webhook token algorithm.";
            return false;
        }

        var signingInput = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(apiSecret));
        var expectedSignature = hmac.ComputeHash(signingInput);
        if (!CryptographicOperations.FixedTimeEquals(expectedSignature, signatureBytes))
        {
            error = "Invalid webhook token signature.";
            return false;
        }

        using var payloadDoc = JsonDocument.Parse(payloadBytes);
        var root = payloadDoc.RootElement;

        if (!string.IsNullOrWhiteSpace(expectedApiKey) &&
            root.TryGetProperty("iss", out var issProp) &&
            !string.Equals(issProp.GetString(), expectedApiKey, StringComparison.Ordinal))
        {
            error = "Webhook token issuer mismatch.";
            return false;
        }

        var nowUnix = nowUtc.ToUnixTimeSeconds();
        var skewSeconds = (long)Math.Max(0, clockSkew.TotalSeconds);

        if (root.TryGetProperty("exp", out var expProp) && expProp.TryGetInt64(out var expUnix))
        {
            if (nowUnix - skewSeconds > expUnix)
            {
                error = "Webhook token has expired.";
                return false;
            }
        }

        if (root.TryGetProperty("nbf", out var nbfProp) && nbfProp.TryGetInt64(out var nbfUnix))
        {
            if (nowUnix + skewSeconds < nbfUnix)
            {
                error = "Webhook token is not yet valid.";
                return false;
            }
        }

        if (!root.TryGetProperty("sha256", out var shaProp) || string.IsNullOrWhiteSpace(shaProp.GetString()))
        {
            error = "Webhook token is missing sha256 claim.";
            return false;
        }

        var claimedSha = shaProp.GetString()!.Trim();
        var actualBodyHashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawBody));
        var actualBase64 = Convert.ToBase64String(actualBodyHashBytes);
        var actualBase64Url = Base64UrlEncode(actualBodyHashBytes);
        var actualHex = Convert.ToHexString(actualBodyHashBytes);

        var matches = FixedTimeEqualsString(claimedSha, actualBase64) ||
                      FixedTimeEqualsString(claimedSha, actualBase64Url) ||
                      FixedTimeEqualsString(claimedSha.ToUpperInvariant(), actualHex);

        if (!matches)
        {
            error = "Webhook body hash mismatch.";
            return false;
        }

        return true;
    }

    private static bool FixedTimeEqualsString(string a, string b)
    {
        var aBytes = Encoding.UTF8.GetBytes(a);
        var bBytes = Encoding.UTF8.GetBytes(b);
        return aBytes.Length == bBytes.Length && CryptographicOperations.FixedTimeEquals(aBytes, bBytes);
    }

    public static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] Base64UrlDecode(string input)
    {
        var padded = input.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }

    private sealed class LiveKitJwtPayload
    {
        public string Iss { get; set; } = string.Empty;
        public string Sub { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public long Nbf { get; set; }
        public long Exp { get; set; }
        public string Jti { get; set; } = string.Empty;
        public LiveKitVideoGrant Video { get; set; } = new();
    }
}

public sealed class LiveKitVideoGrant
{
    public string? Room { get; set; }
    public bool? RoomJoin { get; set; }
    public bool? RoomCreate { get; set; }
    public bool? RoomList { get; set; }
    public bool? RoomAdmin { get; set; }
    public bool? RoomRecord { get; set; }
    public bool? CanPublish { get; set; }
    public bool? CanSubscribe { get; set; }
    public bool? CanPublishData { get; set; }
    public IReadOnlyCollection<string>? CanPublishSources { get; set; }
}
