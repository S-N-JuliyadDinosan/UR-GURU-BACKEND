using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using URGuru.Integrations.ExamMunnodi.Contracts;

namespace URGuru.Integrations.ExamMunnodi;

public sealed class ExamMunnodiClient : IExamMunnodiClient
{
    private readonly HttpClient _httpClient;
    private readonly ExamMunnodiOptions _options;
    private readonly ILogger<ExamMunnodiClient> _logger;

    public ExamMunnodiClient(
        HttpClient httpClient,
        IOptions<ExamMunnodiOptions> options,
        ILogger<ExamMunnodiClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ExamMunnodiQuestionSummary>> GetQuestionsByTopicAsync(string topicId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.BaseUrl))
        {
            _logger.LogWarning("Exam Munnodi BaseUrl is not configured. External question retrieval is unavailable.");
            return [];
        }

        try
        {
            var response = await _httpClient.GetFromJsonAsync<IReadOnlyList<ExamMunnodiQuestionSummary>>(
                $"/api/topics/{topicId}/questions", cancellationToken);
            return response ?? [];
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve questions from Exam Munnodi for topic {TopicId}", topicId);
            throw;
        }
    }

    public async Task<ExamMunnodiQuestionDetail?> GetQuestionDetailAsync(string questionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.BaseUrl))
        {
            _logger.LogWarning("Exam Munnodi BaseUrl is not configured. External question detail retrieval is unavailable.");
            return null;
        }

        try
        {
            return await _httpClient.GetFromJsonAsync<ExamMunnodiQuestionDetail>(
                $"/api/questions/{questionId}", cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve question detail from Exam Munnodi for question {QuestionId}", questionId);
            throw;
        }
    }
}
