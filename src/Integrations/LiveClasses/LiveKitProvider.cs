using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using URGuru.Integrations.Abstractions;

namespace URGuru.Integrations.LiveClasses;

public sealed class LiveKitProvider : ILiveVideoProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private readonly LiveKitOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<LiveKitProvider> _logger;
    private readonly Uri? _httpBaseUri;

    public LiveKitProvider(
        HttpClient httpClient,
        IOptions<LiveKitOptions> options,
        TimeProvider clock,
        ILogger<LiveKitProvider> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
        _httpBaseUri = ResolveHttpBaseUri(_options.Url);
    }

    public bool IsAvailable =>
        _httpBaseUri is not null &&
        !string.IsNullOrWhiteSpace(_options.ApiKey) &&
        !string.IsNullOrWhiteSpace(_options.ApiSecret);

    public string ClientUrl => _options.Url;

    public LiveJoinTokenResult CreateJoinToken(LiveJoinTokenRequest request)
    {
        EnsureConfigured();

        var nowUtc = _clock.GetUtcNow();
        var ttl = request.TtlOverride ?? TimeSpan.FromMinutes(Math.Max(1, _options.TokenTtlMinutes));
        var expiresAtUtc = nowUtc.Add(ttl);

        var grant = new LiveKitVideoGrant
        {
            Room = request.RoomName,
            RoomJoin = true,
            RoomCreate = false,
            RoomList = false,
            RoomAdmin = false,
            RoomRecord = false,
            CanPublish = request.CanPublish,
            CanSubscribe = request.CanSubscribe,
            CanPublishData = true,
            CanPublishSources = request.CanPublishSources.ToArray()
        };

        var displayName = string.IsNullOrWhiteSpace(request.ParticipantName)
            ? request.ParticipantRoleLabel
            : request.ParticipantName.Trim();

        var token = LiveKitJwtHelper.CreateAccessToken(
            _options.ApiKey,
            _options.ApiSecret,
            request.ParticipantIdentity,
            displayName,
            nowUtc.AddSeconds(-5),
            expiresAtUtc,
            grant);

        return new LiveJoinTokenResult(token, expiresAtUtc);
    }

    public async Task EnsureRoomAsync(string roomName, TimeSpan? emptyTimeout = null, CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        var payload = new
        {
            name = roomName,
            empty_timeout = (int)Math.Max(60, (emptyTimeout ?? TimeSpan.FromMinutes(10)).TotalSeconds)
        };
        var adminToken = LiveKitJwtHelper.CreateRoomAdminToken(
            _options.ApiKey, _options.ApiSecret, roomName,
            roomCreate: true, roomList: false, roomAdmin: true,
            _clock.GetUtcNow(), TimeSpan.FromMinutes(2));

        await SendTwirpAsync("CreateRoom", payload, adminToken, idempotentRetry: true, ignoreNotFound: false, cancellationToken);
    }

    public async Task DeleteRoomAsync(string roomName, CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        var payload = new { room = roomName };
        var adminToken = LiveKitJwtHelper.CreateRoomAdminToken(
            _options.ApiKey, _options.ApiSecret, roomName,
            roomCreate: true, roomList: false, roomAdmin: false,
            _clock.GetUtcNow(), TimeSpan.FromMinutes(2));

        await SendTwirpAsync("DeleteRoom", payload, adminToken, idempotentRetry: true, ignoreNotFound: true, cancellationToken);
    }

    public async Task<IReadOnlyList<LiveRoomParticipant>> ListParticipantsAsync(string roomName, CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        var payload = new { room = roomName };
        var adminToken = LiveKitJwtHelper.CreateRoomAdminToken(
            _options.ApiKey, _options.ApiSecret, roomName,
            roomCreate: false, roomList: false, roomAdmin: true,
            _clock.GetUtcNow(), TimeSpan.FromMinutes(2));

        var json = await SendTwirpAsync("ListParticipants", payload, adminToken, idempotentRetry: true, ignoreNotFound: true, cancellationToken);
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("participants", out var participantsEl) ||
            participantsEl.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<LiveRoomParticipant>();
        foreach (var p in participantsEl.EnumerateArray())
        {
            var sid = p.TryGetProperty("sid", out var sidEl) ? sidEl.GetString() ?? "" : "";
            var identity = p.TryGetProperty("identity", out var idEl) ? idEl.GetString() ?? "" : "";
            var tracks = new List<LiveRoomTrack>();
            if (p.TryGetProperty("tracks", out var tracksEl) && tracksEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var t in tracksEl.EnumerateArray())
                {
                    tracks.Add(new LiveRoomTrack(
                        Sid: t.TryGetProperty("sid", out var tSid) ? tSid.GetString() ?? "" : "",
                        Type: t.TryGetProperty("type", out var tType) ? tType.ToString() : "",
                        Source: t.TryGetProperty("source", out var tSrc) ? tSrc.ToString() : "",
                        Muted: t.TryGetProperty("muted", out var tMuted) && tMuted.ValueKind == JsonValueKind.True));
                }
            }
            list.Add(new LiveRoomParticipant(sid, identity, tracks));
        }

        return list;
    }

    public async Task UpdateParticipantPermissionsAsync(
        string roomName,
        string participantIdentity,
        bool canPublish,
        bool canSubscribe,
        IReadOnlyCollection<string> canPublishSources,
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        var payload = new
        {
            room = roomName,
            identity = participantIdentity,
            permission = new
            {
                can_publish = canPublish,
                can_subscribe = canSubscribe,
                can_publish_data = true,
                can_publish_sources = canPublishSources.ToArray()
            }
        };
        var adminToken = LiveKitJwtHelper.CreateRoomAdminToken(
            _options.ApiKey, _options.ApiSecret, roomName,
            roomCreate: false, roomList: false, roomAdmin: true,
            _clock.GetUtcNow(), TimeSpan.FromMinutes(2));

        await SendTwirpAsync("UpdateParticipant", payload, adminToken, idempotentRetry: true, ignoreNotFound: true, cancellationToken);
    }

    public async Task MutePublishedTrackAsync(
        string roomName,
        string participantIdentity,
        string trackSid,
        bool muted,
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        var payload = new
        {
            room = roomName,
            identity = participantIdentity,
            track_sid = trackSid,
            muted
        };
        var adminToken = LiveKitJwtHelper.CreateRoomAdminToken(
            _options.ApiKey, _options.ApiSecret, roomName,
            roomCreate: false, roomList: false, roomAdmin: true,
            _clock.GetUtcNow(), TimeSpan.FromMinutes(2));

        await SendTwirpAsync("MutePublishedTrack", payload, adminToken, idempotentRetry: true, ignoreNotFound: false, cancellationToken);
    }

    public async Task RemoveParticipantAsync(
        string roomName,
        string participantIdentity,
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        var payload = new
        {
            room = roomName,
            identity = participantIdentity
        };
        var adminToken = LiveKitJwtHelper.CreateRoomAdminToken(
            _options.ApiKey, _options.ApiSecret, roomName,
            roomCreate: false, roomList: false, roomAdmin: true,
            _clock.GetUtcNow(), TimeSpan.FromMinutes(2));

        await SendTwirpAsync("RemoveParticipant", payload, adminToken, idempotentRetry: true, ignoreNotFound: true, cancellationToken);
    }

    public LiveWebhookVerificationResult VerifyAndParseWebhook(string rawBody, string? authorizationHeader)
    {
        if (!IsAvailable)
        {
            return new LiveWebhookVerificationResult(false, "Live video provider is not configured.", null);
        }

        if (string.IsNullOrWhiteSpace(authorizationHeader))
        {
            return new LiveWebhookVerificationResult(false, "Missing Authorization header.", null);
        }

        var token = authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorizationHeader["Bearer ".Length..].Trim()
            : authorizationHeader.Trim();

        if (!LiveKitJwtHelper.VerifyWebhookToken(
                token,
                rawBody,
                _options.ApiKey,
                _options.ApiSecret,
                _clock.GetUtcNow(),
                TimeSpan.FromSeconds(Math.Max(0, _options.WebhookClockSkewSeconds)),
                out var error))
        {
            return new LiveWebhookVerificationResult(false, error ?? "Invalid webhook signature.", null);
        }

        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;
            var eventId = root.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? "" : "";
            var eventType = root.TryGetProperty("event", out var evEl) ? evEl.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(eventType))
            {
                return new LiveWebhookVerificationResult(false, "Webhook payload missing id or event type.", null);
            }

            DateTimeOffset? createdAtUtc = null;
            if (root.TryGetProperty("createdAt", out var createdEl) && createdEl.TryGetInt64(out var createdUnix))
            {
                createdAtUtc = DateTimeOffset.FromUnixTimeSeconds(createdUnix);
            }

            string? roomSid = null;
            string? roomName = null;
            if (root.TryGetProperty("room", out var roomEl) && roomEl.ValueKind == JsonValueKind.Object)
            {
                roomSid = roomEl.TryGetProperty("sid", out var rsEl) ? rsEl.GetString() : null;
                roomName = roomEl.TryGetProperty("name", out var rnEl) ? rnEl.GetString() : null;
            }

            string? participantSid = null;
            string? participantIdentity = null;
            if (root.TryGetProperty("participant", out var partEl) && partEl.ValueKind == JsonValueKind.Object)
            {
                participantSid = partEl.TryGetProperty("sid", out var psEl) ? psEl.GetString() : null;
                participantIdentity = partEl.TryGetProperty("identity", out var piEl) ? piEl.GetString() : null;
            }

            return new LiveWebhookVerificationResult(
                true,
                null,
                new LiveWebhookEventPayload(eventId, eventType, createdAtUtc, roomSid, roomName, participantSid, participantIdentity));
        }
        catch (JsonException)
        {
            return new LiveWebhookVerificationResult(false, "Malformed webhook JSON payload.", null);
        }
    }

    private async Task<string?> SendTwirpAsync(
        string method,
        object payload,
        string bearerToken,
        bool idempotentRetry,
        bool ignoreNotFound,
        CancellationToken cancellationToken)
    {
        var endpoint = new Uri(_httpBaseUri!, $"/twirp/livekit.RoomService/{method}");
        var jsonBody = JsonSerializer.Serialize(payload, JsonOptions);
        var maxAttempts = idempotentRetry ? 2 : 1;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.RequestTimeoutSeconds)));

                using var response = await _httpClient.SendAsync(req, cts.Token);
                var body = await response.Content.ReadAsStringAsync(cts.Token);

                if (response.IsSuccessStatusCode)
                {
                    return body;
                }

                if (ignoreNotFound && response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                if (ignoreNotFound && body.Contains("not_found", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                var isTransient = (int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.RequestTimeout;
                if (isTransient && attempt < maxAttempts)
                {
                    _logger.LogWarning("LiveKit Twirp {Method} returned transient status {StatusCode}; retrying.", method, (int)response.StatusCode);
                    await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
                    continue;
                }

                _logger.LogWarning("LiveKit Twirp {Method} failed with status {StatusCode}.", method, (int)response.StatusCode);
                throw new LiveProviderException($"LiveKit {method} failed with status {(int)response.StatusCode}.", (int)response.StatusCode);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                if (attempt < maxAttempts)
                {
                    _logger.LogWarning("LiveKit Twirp {Method} timed out; retrying.", method);
                    continue;
                }
                throw new LiveProviderException($"LiveKit {method} timed out.", 504);
            }
            catch (HttpRequestException ex)
            {
                if (attempt < maxAttempts)
                {
                    _logger.LogWarning(ex, "LiveKit Twirp {Method} transport error; retrying.", method);
                    await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
                    continue;
                }
                throw new LiveProviderException($"LiveKit {method} transport failure.", 502);
            }
        }

        return null;
    }

    private void EnsureConfigured()
    {
        if (!IsAvailable)
        {
            throw new LiveProviderException("Live video provider is not configured.", 503);
        }
    }

    private static Uri? ResolveHttpBaseUri(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed))
        {
            return null;
        }

        var scheme = parsed.Scheme.ToLowerInvariant() switch
        {
            "wss" => "https",
            "ws" => "http",
            "https" => "https",
            "http" => "http",
            _ => null
        };

        if (scheme is null)
        {
            return null;
        }

        var builder = new UriBuilder(parsed) { Scheme = scheme, Path = string.Empty, Query = string.Empty, Fragment = string.Empty };
        if ((scheme == "https" && parsed.IsDefaultPort) || (scheme == "http" && parsed.IsDefaultPort))
        {
            builder.Port = -1;
        }
        return builder.Uri;
    }
}

public sealed class LiveProviderException : Exception
{
    public int StatusCode { get; }

    public LiveProviderException(string message, int statusCode = 502) : base(message)
    {
        StatusCode = statusCode;
    }
}
