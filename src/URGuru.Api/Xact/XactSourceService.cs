using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using URGuru.Api.Persistence;
using URGuru.Integrations.ExamMunnodi;
using URGuru.Modules.QuestionBank.Domain;

namespace URGuru.Api.Xact;

public sealed class XactSourceService
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private readonly URGuruDbContext _db;
    private readonly IExamMunnodiClient _examMunnodiClient;
    private readonly IOptions<ExamMunnodiOptions> _options;
    private readonly ILogger<XactSourceService> _logger;

    public XactSourceService(
        URGuruDbContext db,
        IExamMunnodiClient examMunnodiClient,
        IOptions<ExamMunnodiOptions> options,
        ILogger<XactSourceService> logger)
    {
        _db = db;
        _examMunnodiClient = examMunnodiClient;
        _options = options;
        _logger = logger;
    }

    public async Task<IReadOnlyList<XactPaperSummary>> GetPapersAsync(
        string? subject,
        int? year,
        string? medium,
        CancellationToken ct = default)
    {
        // Only expose real past papers backed by an active, Approved ExternalQuestionSource
        // and approved paper rights, with actual eligible question counts in that exact medium.
        var approvedPapers = await _db.XactPastPapers
            .AsNoTracking()
            .Where(p => p.IsActive &&
                        p.RightsStatus == "Approved" &&
                        p.Source.IsActive &&
                        p.Source.PermissionStatus == "Approved")
            .Include(p => p.Source)
            .ToListAsync(ct);

        if (approvedPapers.Count == 0)
            return [];

        var subjects = await _db.Subjects
            .AsNoTracking()
            .Where(s => s.IsActive)
            .ToDictionaryAsync(s => s.Id, ct);

        var paperIds = approvedPapers.Select(p => p.Id).ToHashSet();
        var eligibleConceptCounts = await _db.XactQuestionConcepts
            .AsNoTracking()
            .Where(c => c.IsActive &&
                        c.RightsStatus == "Approved" &&
                        c.PastPaperId.HasValue &&
                        paperIds.Contains(c.PastPaperId.Value))
            .Select(c => new
            {
                PaperId = c.PastPaperId!.Value,
                c.Id,
                HasApprovedMediumAndKey = c.Translations.Any(t =>
                    t.IsActive &&
                    t.ApprovalStatus == "Approved" &&
                    t.Medium == c.PastPaper!.Medium &&
                    t.AnswerKeys.Any(k => k.IsActive && k.ApprovalStatus == "Approved"))
            })
            .Where(x => x.HasApprovedMediumAndKey)
            .ToListAsync(ct);

        var countByPaper = eligibleConceptCounts
            .GroupBy(x => x.PaperId)
            .ToDictionary(g => g.Key, g => g.Count());

        var results = new List<XactPaperSummary>();
        foreach (var paper in approvedPapers)
        {
            if (!subjects.TryGetValue(paper.SubjectId, out var sub))
                continue;

            var count = countByPaper.GetValueOrDefault(paper.Id, 0);
            if (count <= 0)
                continue;

            results.Add(new XactPaperSummary(
                PaperId: paper.Id,
                PaperCode: paper.PaperCode,
                Title: paper.Title,
                SubjectId: sub.Id,
                SubjectCode: sub.Code,
                SubjectName: sub.Name,
                Year: paper.Year,
                Medium: paper.Medium,
                AvailableQuestions: count,
                SourceProvider: paper.Source.ProviderCode,
                Attribution: paper.Attribution,
                ContentRightsStatus: paper.RightsStatus));
        }

        IEnumerable<XactPaperSummary> query = results;
        if (!string.IsNullOrWhiteSpace(subject))
        {
            query = query.Where(p =>
                string.Equals(p.SubjectCode, subject.Trim(), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.SubjectName, subject.Trim(), StringComparison.OrdinalIgnoreCase) ||
                p.SubjectId.ToString().Equals(subject.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (year.HasValue)
            query = query.Where(p => p.Year == year.Value);

        if (!string.IsNullOrWhiteSpace(medium))
            query = query.Where(p => string.Equals(p.Medium, medium.Trim(), StringComparison.OrdinalIgnoreCase));

        return query.OrderByDescending(p => p.Year).ThenBy(p => p.SubjectName).ToList();
    }

    public async Task<IReadOnlyList<XactTopicSummary>> GetTopicsAsync(
        string? subject,
        string? medium = null,
        CancellationToken ct = default)
    {
        // Return only real topics backed by approved concepts, translations (for requested medium if provided),
        // approved answer keys, and an active Approved ExternalQuestionSource.
        var subjects = await _db.Subjects
            .AsNoTracking()
            .Where(s => s.IsActive)
            .ToDictionaryAsync(s => s.Id, ct);

        var eligibleTranslations = await _db.XactQuestionTranslations
            .AsNoTracking()
            .Where(t => t.IsActive &&
                        t.ApprovalStatus == "Approved" &&
                        t.QuestionConcept.IsActive &&
                        t.QuestionConcept.RightsStatus == "Approved" &&
                        t.QuestionConcept.Source.IsActive &&
                        t.QuestionConcept.Source.PermissionStatus == "Approved" &&
                        t.AnswerKeys.Any(k => k.IsActive && k.ApprovalStatus == "Approved"))
            .Select(t => new
            {
                t.QuestionConcept.SubjectId,
                t.QuestionConcept.TopicId,
                t.QuestionConcept.TopicName,
                t.Medium,
                t.QuestionConcept.CanonicalQuestionKey,
                ProviderCode = t.QuestionConcept.Source.ProviderCode,
            })
            .ToListAsync(ct);

        var grouped = eligibleTranslations
            .Where(x => string.IsNullOrWhiteSpace(medium) || string.Equals(x.Medium, medium.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(x => subjects.ContainsKey(x.SubjectId))
            .GroupBy(x => new { x.SubjectId, x.TopicId, x.TopicName, x.Medium, x.ProviderCode })
            .Select(g =>
            {
                var sub = subjects[g.Key.SubjectId];
                return new XactTopicSummary(
                    TopicId: g.Key.TopicId,
                    Name: g.Key.TopicName,
                    SubjectId: sub.Id,
                    SubjectCode: sub.Code,
                    SubjectName: sub.Name,
                    Medium: g.Key.Medium,
                    AvailableQuestionCount: g.Select(x => x.CanonicalQuestionKey).Distinct().Count(),
                    SourceProvider: g.Key.ProviderCode);
            })
            .ToList();

        IEnumerable<XactTopicSummary> query = grouped;
        if (!string.IsNullOrWhiteSpace(subject))
        {
            var s = subject.Trim();
            query = query.Where(t =>
                string.Equals(t.SubjectCode, s, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.SubjectName, s, StringComparison.OrdinalIgnoreCase) ||
                t.SubjectId.ToString().Equals(s, StringComparison.OrdinalIgnoreCase));
        }

        return query.OrderBy(t => t.SubjectCode).ThenBy(t => t.Name).ToList();
    }

    public async Task<IReadOnlyList<XactQuestionPreview>> GetQuestionPreviewsAsync(
        string topicId,
        string? medium,
        int? limit,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(topicId) || string.IsNullOrWhiteSpace(medium))
            return [];

        var maxCount = Math.Clamp(limit ?? 10, 1, 50);
        var normalizedTopic = topicId.Trim();
        var normalizedMedium = medium.Trim();

        // Pull strictly approved items from local verified QuestionBank snapshots/versions;
        // never fabricate sample stems, fallback options, or unapproved translations.
        var approved = await _db.XactQuestionTranslations
            .AsNoTracking()
            .Where(t => t.IsActive &&
                        t.ApprovalStatus == "Approved" &&
                        t.Medium == normalizedMedium &&
                        t.QuestionConcept.IsActive &&
                        t.QuestionConcept.RightsStatus == "Approved" &&
                        t.QuestionConcept.TopicId == normalizedTopic &&
                        t.QuestionConcept.Source.IsActive &&
                        t.QuestionConcept.Source.PermissionStatus == "Approved" &&
                        t.AnswerKeys.Any(k => k.IsActive && k.ApprovalStatus == "Approved"))
            .Include(t => t.QuestionConcept)
            .ThenInclude(c => c.Source)
            .Include(t => t.AnswerKeys)
            .OrderBy(t => t.QuestionConcept.CanonicalQuestionKey)
            .ThenByDescending(t => t.VersionNumber)
            .ToListAsync(ct);

        var deduped = approved
            .GroupBy(t => t.QuestionConcept.CanonicalQuestionKey)
            .Select(g => g.First())
            .Take(maxCount)
            .ToList();

        var previews = new List<XactQuestionPreview>(deduped.Count);
        foreach (var t in deduped)
        {
            var opts = ParseOptions(t.OptionsJson);
            if (opts.Count < 2)
                continue;

            var hasExp = t.AnswerKeys.Any(k =>
                k.IsActive &&
                k.ApprovalStatus == "Approved" &&
                !string.IsNullOrWhiteSpace(k.WrittenExplanation));

            previews.Add(new XactQuestionPreview(
                QuestionId: t.QuestionConcept.CanonicalQuestionKey,
                TopicId: t.QuestionConcept.TopicId,
                TopicName: t.QuestionConcept.TopicName,
                Medium: t.Medium,
                Stem: t.Stem,
                Options: opts,
                OptionCount: opts.Count,
                SourcePaperYear: t.QuestionConcept.SourcePaperYear,
                SourceProvider: t.QuestionConcept.Source.ProviderCode,
                Attribution: t.QuestionConcept.Attribution,
                HasExplanationAvailable: hasExp));
        }

        return previews;
    }

    public const string DefaultProviderCode = "EXAM_MUNNODI";

    public bool IsExternalConfigured => !string.IsNullOrWhiteSpace(_options.Value.BaseUrl);

    public async Task<ExternalQuestionSource?> ResolveActiveSourceAsync(
        string? providerCode,
        CancellationToken ct = default)
    {
        var normalized = string.IsNullOrWhiteSpace(providerCode)
            ? DefaultProviderCode
            : providerCode.Trim().ToUpperInvariant();

        var source = await _db.ExternalQuestionSources
            .FirstOrDefaultAsync(s => s.ProviderCode == normalized, ct);

        if (source is null && normalized == DefaultProviderCode)
        {
            source = new ExternalQuestionSource
            {
                Id = Guid.NewGuid(),
                ProviderCode = DefaultProviderCode,
                DisplayName = "Exam Munnodi External Question Provider",
                IsActive = true,
                PermissionStatus = "PendingReview",
                PermissionReference = "MOU-EXAM-MUNNODI-2026-DRAFT",
                AllowedCachingPolicy = "ReferenceOnly",
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            _db.ExternalQuestionSources.Add(source);
            await _db.SaveChangesAsync(ct);
        }

        return source is { IsActive: true } ? source : null;
    }

    public async Task<(bool Exists, string? Stem, IReadOnlyList<string>? Options)> TryResolveSafeQuestionPreviewAsync(
        string externalQuestionId,
        CancellationToken ct = default)
    {
        if (!IsExternalConfigured)
        {
            return (true, null, null);
        }

        try
        {
            // Never return CorrectOptionIndex or Explanation from external provider in previews/papers.
            var detail = await _examMunnodiClient.GetQuestionDetailAsync(externalQuestionId, ct);
            if (detail is null)
            {
                return (false, null, null);
            }

            return (true, detail.Stem, detail.Options);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "External lookup failed for question {QuestionId}; falling back to reference-only mode.", externalQuestionId);
            return (true, null, null);
        }
    }

    public async Task<XactSourceHealth> CheckSourceStatusAsync(CancellationToken ct = default)
    {
        var source = await _db.ExternalQuestionSources
            .AsNoTracking()
            .Where(s => s.ProviderCode == "EXAM_MUNNODI")
            .FirstOrDefaultAsync(ct);

        if (source is null)
        {
            return new XactSourceHealth(
                ProviderCode: "EXAM_MUNNODI",
                DisplayName: "Exam Munnodi External Question Provider",
                IsActive: false,
                PermissionStatus: "PendingReview",
                PermissionReference: null,
                AllowedCachingPolicy: "ReferenceOnly",
                IsExternalServiceReachable: false,
                ServiceStatus: "Unconfigured",
                Message: "No ExternalQuestionSource record is registered. Source content remains blocked pending OD-07/OD-08.",
                CheckedAtUtc: DateTimeOffset.UtcNow);
        }

        var isConfigured = !string.IsNullOrWhiteSpace(_options.Value.BaseUrl);
        var isReachable = false;
        var message = $"Source permission status is '{source.PermissionStatus}' with caching policy '{source.AllowedCachingPolicy}'.";

        if (isConfigured)
        {
            try
            {
                await _examMunnodiClient.GetQuestionsByTopicAsync("HEALTH_CHECK", ct);
                isReachable = true;
                message = $"Exam Munnodi endpoint reachable. Permission status: {source.PermissionStatus}.";
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Exam Munnodi health check ping failed");
                message = "Exam Munnodi endpoint check failed.";
            }
        }
        else
        {
            message = $"ExamMunnodi:BaseUrl is not configured. Permission status: {source.PermissionStatus}.";
        }

        return new XactSourceHealth(
            ProviderCode: source.ProviderCode,
            DisplayName: source.DisplayName,
            IsActive: source.IsActive,
            PermissionStatus: source.PermissionStatus,
            PermissionReference: source.PermissionReference,
            AllowedCachingPolicy: source.AllowedCachingPolicy,
            IsExternalServiceReachable: isReachable,
            ServiceStatus: isReachable && source.IsActive && source.PermissionStatus == "Approved"
                ? "Healthy"
                : (isConfigured ? "PendingRightsOrDegraded" : "ConfigPending"),
            Message: message,
            CheckedAtUtc: DateTimeOffset.UtcNow);
    }

    internal static IReadOnlyList<XactQuestionPreviewOption> ParseOptions(string optionsJson)
    {
        try
        {
            return JsonSerializer.Deserialize<List<XactQuestionPreviewOption>>(optionsJson, JsonOpts) ?? [];
        }
        catch
        {
            return [];
        }
    }
}
