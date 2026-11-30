using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using URGuru.Integrations.Abstractions;

namespace URGuru.Integrations.Sandbox;

/// <summary>
/// Development-only provider settings. Secrets here sign sandbox webhooks/join tokens and must never be
/// reused for a real provider. Non-Development hosts bind the Unavailable* providers instead.
/// </summary>
public sealed class SandboxProviderOptions
{
    public const string SectionName = "SandboxProviders";
    public string PaymentWebhookSecret { get; set; } = "DEV_ONLY_SANDBOX_PAYMENT_WEBHOOK_SECRET_0123456789";
    public string PaymentCheckoutBaseUrl { get; set; } = "https://sandbox.payments.urguru.local/checkout";
    public string LiveSigningSecret { get; set; } = "DEV_ONLY_SANDBOX_LIVE_SIGNING_SECRET_0123456789";
    public string LiveJoinBaseUrl { get; set; } = "https://sandbox.live.urguru.local/room";
}

internal static class Hmac
{
    public static string Sign(string secret, string payload) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(payload)));

    public static bool Verify(string secret, string payload, string? signature)
    {
        if (string.IsNullOrWhiteSpace(signature)) return false;
        var expected = Encoding.ASCII.GetBytes(Sign(secret, payload));
        var actual = Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}

public sealed class SandboxPaymentGateway(IOptions<SandboxProviderOptions> options) : IPaymentGateway
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public bool IsAvailable => true;
    public string ProviderName => "Sandbox";

    public Task<PaymentInitiation> InitiateAsync(PaymentInitiationRequest request, CancellationToken cancellationToken)
    {
        var transactionId = $"SBX-{request.PaymentId:N}";
        var fields = new Dictionary<string, string>
        {
            ["order_id"] = request.OrderId.ToString(),
            ["payment_id"] = request.PaymentId.ToString(),
            ["amount"] = request.Amount.ToString("0.00", CultureInfo.InvariantCulture),
            ["currency"] = request.CurrencyCode,
            ["items"] = request.Description
        };
        return Task.FromResult(new PaymentInitiation(transactionId,
            $"{options.Value.PaymentCheckoutBaseUrl}/{transactionId}", fields));
    }

    public bool VerifyWebhookSignature(string rawBody, string? signature) =>
        Hmac.Verify(options.Value.PaymentWebhookSecret, rawBody, signature);

    public PaymentWebhookEvent? ParseWebhook(string rawBody)
    {
        try
        {
            var evt = JsonSerializer.Deserialize<PaymentWebhookEvent>(rawBody, Json);
            return evt is null || string.IsNullOrWhiteSpace(evt.EventId) ||
                   string.IsNullOrWhiteSpace(evt.ProviderTransactionId) ||
                   evt.Status is not ("Completed" or "Failed") ? null : evt;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Helper for local manual testing and integration tests: signs a sandbox webhook body.</summary>
    public string Sign(string rawBody) => Hmac.Sign(options.Value.PaymentWebhookSecret, rawBody);
}

public sealed class SandboxLiveVideoProvider(IOptions<SandboxProviderOptions> options) : ILiveVideoProvider
{
    public bool IsAvailable => true;
    public string ProviderName => "Sandbox";

    public Task<string> EnsureRoomAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult($"sbx-room-{sessionId:N}");

    public LiveJoinCredential IssueJoinCredential(string roomId, string participantId, string displayName,
        LiveParticipantRole role, DateTimeOffset expiresAtUtc)
    {
        var claims = JsonSerializer.Serialize(new
        {
            room = roomId, sub = participantId, name = displayName, role = role.ToString(),
            exp = expiresAtUtc.ToUnixTimeSeconds()
        });
        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(claims)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var token = $"{payload}.{Hmac.Sign(options.Value.LiveSigningSecret, payload)}";
        return new LiveJoinCredential(token, $"{options.Value.LiveJoinBaseUrl}/{roomId}", expiresAtUtc);
    }

    public bool VerifyWebhookSignature(string rawBody, string? signature) =>
        Hmac.Verify(options.Value.LiveSigningSecret, rawBody, signature);

    public string Sign(string rawBody) => Hmac.Sign(options.Value.LiveSigningSecret, rawBody);
}

/// <summary>Fail-closed providers for hosts where no vendor has been configured.</summary>
public sealed class UnavailablePaymentGateway : IPaymentGateway
{
    public bool IsAvailable => false;
    public string ProviderName => "Unavailable";
    public Task<PaymentInitiation> InitiateAsync(PaymentInitiationRequest request, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No payment gateway is configured.");
    public bool VerifyWebhookSignature(string rawBody, string? signature) => false;
    public PaymentWebhookEvent? ParseWebhook(string rawBody) => null;
}

public sealed class UnavailableLiveVideoProvider : ILiveVideoProvider
{
    public bool IsAvailable => false;
    public string ProviderName => "Unavailable";
    public Task<string> EnsureRoomAsync(Guid sessionId, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No live video provider is configured.");
    public LiveJoinCredential IssueJoinCredential(string roomId, string participantId, string displayName,
        LiveParticipantRole role, DateTimeOffset expiresAtUtc) =>
        throw new InvalidOperationException("No live video provider is configured.");
    public bool VerifyWebhookSignature(string rawBody, string? signature) => false;
}

public sealed class UnavailableXactQuestionSource : IXactQuestionSource
{
    public bool IsAvailable => false;
    public string ProviderCode => "EXAM_MUNNODI";
    public Task<IReadOnlyList<XactSourcePaper>> GetPapersAsync(string? s, int? y, string? m, CancellationToken ct) =>
        throw new InvalidOperationException("Exam Munnodi is not configured.");
    public Task<IReadOnlyList<XactSourceTopic>> GetTopicsAsync(string? s, CancellationToken ct) =>
        throw new InvalidOperationException("Exam Munnodi is not configured.");
    public Task<IReadOnlyList<XactSourceQuestion>> GetQuestionsAsync(XactQuestionQuery q, CancellationToken ct) =>
        throw new InvalidOperationException("Exam Munnodi is not configured.");
    public Task<IReadOnlyList<XactSourceQuestion>> GetQuestionsByIdsAsync(IReadOnlyCollection<string> ids,
        CancellationToken ct) => throw new InvalidOperationException("Exam Munnodi is not configured.");
    public Task<IReadOnlyList<XactSourceQuestionWithAnswer>> GetAnswerKeysAsync(IReadOnlyCollection<string> ids,
        CancellationToken ct) => throw new InvalidOperationException("Exam Munnodi is not configured.");
    public Task<XactSourceHealth> CheckHealthAsync(CancellationToken ct) =>
        Task.FromResult(new XactSourceHealth(false, ProviderCode, "Unconfigured",
            "Exam Munnodi BaseUrl is not configured and content rights are pending formal approval."));
}

/// <summary>
/// Deterministic Development catalogue standing in for Exam Munnodi until its API documentation and
/// content-rights approval arrive. Content is clearly labelled as sandbox data.
/// </summary>
public sealed class SandboxXactQuestionSource : IXactQuestionSource
{
    public const string Code = "SANDBOX";
    private static readonly string[] Subjects = ["BIO", "CHEM", "PHYS", "CMATH"];
    private static readonly string[] Mediums = ["Tamil", "Sinhala", "English"];
    private static readonly int[] Years = [2021, 2022, 2023, 2024, 2025];
    private const int QuestionsPerPaper = 20;
    private const int TopicsPerSubject = 4;

    private static readonly Dictionary<string, string[]> TopicNames = new()
    {
        ["BIO"] = ["Cell biology", "Genetics", "Plant physiology", "Ecology"],
        ["CHEM"] = ["Atomic structure", "Organic chemistry", "Chemical equilibrium", "Electrochemistry"],
        ["PHYS"] = ["Mechanics", "Waves and oscillations", "Electricity", "Thermal physics"],
        ["CMATH"] = ["Algebra", "Calculus", "Statics", "Probability"]
    };

    private static readonly Lazy<IReadOnlyList<(XactSourceQuestion Q, int Answer)>> All = new(Build);

    public bool IsAvailable => true;
    public string ProviderCode => Code;

    private static IReadOnlyList<(XactSourceQuestion, int)> Build()
    {
        var list = new List<(XactSourceQuestion, int)>();
        foreach (var subject in Subjects)
        foreach (var year in Years)
        foreach (var medium in Mediums)
        {
            var paperId = PaperId(subject, year, medium);
            for (var n = 1; n <= QuestionsPerPaper; n++)
            {
                var topicIndex = (n - 1) % TopicsPerSubject;
                var topicName = TopicNames[subject][topicIndex];
                var answer = (n * 7 + year) % 4;
                list.Add((new XactSourceQuestion($"{paperId}-Q{n:00}", subject, paperId,
                    TopicId(subject, topicIndex), year, medium,
                    $"[Sandbox] {subject} {year} ({medium}) Q{n}: sample question on {topicName}.",
                    ["Option A", "Option B", "Option C", "Option D"]), answer));
            }
        }
        return list;
    }

    private static string PaperId(string subject, int year, string medium) => $"SBX-{subject}-{year}-{medium[0]}";
    private static string TopicId(string subject, int index) => $"SBX-{subject}-T{index + 1}";

    public Task<IReadOnlyList<XactSourcePaper>> GetPapersAsync(string? subjectCode, int? year, string? medium,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<XactSourcePaper> papers = (from s in Subjects
            from y in Years
            from m in Mediums
            where (subjectCode == null || string.Equals(s, subjectCode, StringComparison.OrdinalIgnoreCase)) &&
                  (year == null || y == year) &&
                  (medium == null || string.Equals(m, medium, StringComparison.OrdinalIgnoreCase))
            select new XactSourcePaper(PaperId(s, y, m), s, y, m, $"{s} A/L {y} past paper ({m}) [Sandbox]",
                QuestionsPerPaper)).ToList();
        return Task.FromResult(papers);
    }

    public Task<IReadOnlyList<XactSourceTopic>> GetTopicsAsync(string? subjectCode, CancellationToken cancellationToken)
    {
        IReadOnlyList<XactSourceTopic> topics = Subjects
            .Where(s => subjectCode == null || string.Equals(s, subjectCode, StringComparison.OrdinalIgnoreCase))
            .SelectMany(s => TopicNames[s].Select((name, i) => new XactSourceTopic(TopicId(s, i), s, name)))
            .ToList();
        return Task.FromResult(topics);
    }

    public Task<IReadOnlyList<XactSourceQuestion>> GetQuestionsAsync(XactQuestionQuery query,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<XactSourceQuestion> rows = All.Value.Select(x => x.Q)
            .Where(q => string.Equals(q.SubjectCode, query.SubjectCode, StringComparison.OrdinalIgnoreCase) &&
                        (query.Medium == null || string.Equals(q.Medium, query.Medium, StringComparison.OrdinalIgnoreCase)) &&
                        (query.PaperId == null || q.PaperId == query.PaperId) &&
                        (query.Year == null || q.Year == query.Year) &&
                        (query.TopicIds == null || query.TopicIds.Count == 0 || query.TopicIds.Contains(q.TopicId)))
            .Take(Math.Clamp(query.Limit, 1, 500)).ToList();
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<XactSourceQuestion>> GetQuestionsByIdsAsync(IReadOnlyCollection<string> questionIds,
        CancellationToken cancellationToken)
    {
        var wanted = questionIds.ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<XactSourceQuestion> rows = All.Value.Select(x => x.Q).Where(q => wanted.Contains(q.QuestionId)).ToList();
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<XactSourceQuestionWithAnswer>> GetAnswerKeysAsync(IReadOnlyCollection<string> questionIds,
        CancellationToken cancellationToken)
    {
        var wanted = questionIds.ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<XactSourceQuestionWithAnswer> rows = All.Value.Where(x => wanted.Contains(x.Q.QuestionId))
            .Select(x => new XactSourceQuestionWithAnswer(x.Q.QuestionId, x.Answer,
                $"[Sandbox] Option {(char)('A' + x.Answer)} is correct for this sample question."))
            .ToList();
        return Task.FromResult(rows);
    }

    public Task<XactSourceHealth> CheckHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new XactSourceHealth(true, Code, "Sandbox",
            "Development sandbox catalogue. Real Exam Munnodi content requires formal rights approval."));
}
