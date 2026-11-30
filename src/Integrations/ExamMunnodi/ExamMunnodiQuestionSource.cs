using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using URGuru.Integrations.Abstractions;

namespace URGuru.Integrations.ExamMunnodi;

/// <summary>
/// PROVISIONAL HTTP adapter for the Exam Munnodi catalogue. Routes and payload shapes are placeholders until
/// official API documentation, rate limits and content-rights approval are received (Critical Notes).
/// Bound only when ExamMunnodi:BaseUrl is configured.
/// </summary>
public sealed class ExamMunnodiQuestionSource(HttpClient http, IOptions<ExamMunnodiOptions> options,
    ILogger<ExamMunnodiQuestionSource> logger) : IXactQuestionSource
{
    public bool IsAvailable => !string.IsNullOrWhiteSpace(options.Value.BaseUrl);
    public string ProviderCode => "EXAM_MUNNODI";

    public async Task<IReadOnlyList<XactSourcePaper>> GetPapersAsync(string? subjectCode, int? year, string? medium,
        CancellationToken cancellationToken) =>
        await http.GetFromJsonAsync<List<XactSourcePaper>>(
            $"/api/papers?subject={Uri.EscapeDataString(subjectCode ?? "")}&year={year}&medium={Uri.EscapeDataString(medium ?? "")}",
            cancellationToken) ?? [];

    public async Task<IReadOnlyList<XactSourceTopic>> GetTopicsAsync(string? subjectCode,
        CancellationToken cancellationToken) =>
        await http.GetFromJsonAsync<List<XactSourceTopic>>(
            $"/api/topics?subject={Uri.EscapeDataString(subjectCode ?? "")}", cancellationToken) ?? [];

    public async Task<IReadOnlyList<XactSourceQuestion>> GetQuestionsAsync(XactQuestionQuery query,
        CancellationToken cancellationToken)
    {
        var topics = string.Join(',', query.TopicIds ?? []);
        return await http.GetFromJsonAsync<List<XactSourceQuestion>>(
            $"/api/questions?subject={Uri.EscapeDataString(query.SubjectCode)}&medium={Uri.EscapeDataString(query.Medium ?? "")}" +
            $"&paper={Uri.EscapeDataString(query.PaperId ?? "")}&topics={Uri.EscapeDataString(topics)}" +
            $"&year={query.Year}&limit={query.Limit}", cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<XactSourceQuestion>> GetQuestionsByIdsAsync(IReadOnlyCollection<string> questionIds,
        CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("/api/questions/by-ids", new { questionIds }, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<List<XactSourceQuestion>>(cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<XactSourceQuestionWithAnswer>> GetAnswerKeysAsync(
        IReadOnlyCollection<string> questionIds, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("/api/questions/answer-keys", new { questionIds },
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<List<XactSourceQuestionWithAnswer>>(cancellationToken) ?? [];
    }

    public async Task<XactSourceHealth> CheckHealthAsync(CancellationToken cancellationToken)
    {
        if (!IsAvailable)
            return new XactSourceHealth(false, ProviderCode, "Unconfigured", "ExamMunnodi:BaseUrl is not configured.");
        try
        {
            using var response = await http.GetAsync("/api/health", cancellationToken);
            return new XactSourceHealth(response.IsSuccessStatusCode, ProviderCode, "Live",
                $"HTTP {(int)response.StatusCode}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Exam Munnodi health check failed");
            return new XactSourceHealth(false, ProviderCode, "Live", "Source unreachable.");
        }
    }
}
