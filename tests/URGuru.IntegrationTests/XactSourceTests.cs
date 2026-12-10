using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Persistence;
using URGuru.Api.Xact;
using URGuru.BuildingBlocks.Security;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.QuestionBank.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class XactSourceTests
{
    internal static readonly Guid BioSubjectId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    internal static readonly Guid ChemSubjectId = Guid.Parse("66666666-6666-6666-6666-666666666662");

    [Fact]
    public async Task Unapproved_or_unseeded_catalog_fails_closed_without_fabricating_papers_topics_or_samples()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        await AuthFlowTests.RegisterAndVerify(client, host, "xact.student@example.test");
        var tokens = await AuthFlowTests.Login(client, "xact.student@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        var papersResp = await client.GetAsync("/api/v1/xact/catalog/papers");
        Assert.Equal(HttpStatusCode.OK, papersResp.StatusCode);
        var papers = await papersResp.Content.ReadFromJsonAsync<List<XactPaperSummary>>();
        Assert.NotNull(papers);
        Assert.Empty(papers);

        var topicsResp = await client.GetAsync("/api/v1/xact/catalog/topics");
        Assert.Equal(HttpStatusCode.OK, topicsResp.StatusCode);
        var topics = await topicsResp.Content.ReadFromJsonAsync<List<XactTopicSummary>>();
        Assert.NotNull(topics);
        Assert.Empty(topics);

        var qResp = await client.GetAsync("/api/v1/xact/catalog/questions?topicId=TOPIC-BIO-01&medium=English");
        Assert.Equal(HttpStatusCode.OK, qResp.StatusCode);
        var questions = await qResp.Content.ReadFromJsonAsync<List<XactQuestionPreview>>();
        Assert.NotNull(questions);
        Assert.Empty(questions);

        var badQResp = await client.GetAsync("/api/v1/xact/catalog/questions?topicId=TOPIC-BIO-01");
        Assert.Equal(HttpStatusCode.BadRequest, badQResp.StatusCode);
    }

    [Fact]
    public async Task Approved_source_catalog_returns_exact_medium_papers_topics_and_sanitized_previews()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        await AuthFlowTests.RegisterAndVerify(client, host, "xact.approved@example.test");
        await SeedApprovedBiologyCatalogAsync(host.Services, "English");

        var tokens = await AuthFlowTests.Login(client, "xact.approved@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        // Matching English medium returns the approved paper & topic
        var papers = await client.GetFromJsonAsync<List<XactPaperSummary>>("/api/v1/xact/catalog/papers?subject=BIO&medium=English");
        Assert.NotNull(papers);
        var paper = Assert.Single(papers);
        Assert.Equal("BIO-2023-EN", paper.PaperCode);
        Assert.Equal("Approved", paper.ContentRightsStatus);
        Assert.Equal(2, paper.AvailableQuestions);

        // Opposite medium returns empty rather than silent fallback
        var tamilPapers = await client.GetFromJsonAsync<List<XactPaperSummary>>("/api/v1/xact/catalog/papers?subject=BIO&medium=Tamil");
        Assert.NotNull(tamilPapers);
        Assert.Empty(tamilPapers);

        var topics = await client.GetFromJsonAsync<List<XactTopicSummary>>("/api/v1/xact/catalog/topics?subject=BIO&medium=English");
        Assert.NotNull(topics);
        var topic = Assert.Single(topics);
        Assert.Equal("BIO-CELL", topic.TopicId);
        Assert.Equal(2, topic.AvailableQuestionCount);

        var rawPreviewJson = await client.GetStringAsync("/api/v1/xact/catalog/questions?topicId=BIO-CELL&medium=English&limit=5");
        Assert.DoesNotContain("CorrectOptionId", rawPreviewJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WrittenExplanation", rawPreviewJson, StringComparison.OrdinalIgnoreCase);

        var previews = await client.GetFromJsonAsync<List<XactQuestionPreview>>("/api/v1/xact/catalog/questions?topicId=BIO-CELL&medium=English&limit=5");
        Assert.NotNull(previews);
        Assert.Equal(2, previews.Count);
        Assert.All(previews, q =>
        {
            Assert.Equal("English", q.Medium);
            Assert.Equal("BIO-CELL", q.TopicId);
            Assert.True(q.Options.Count >= 4);
            Assert.DoesNotContain("Sample question stem", q.Stem, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task Source_status_requires_admin_role_and_reports_pending_review_by_default()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // Unauthenticated
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/xact/catalog/status")).StatusCode);

        // Student forbidden
        await AuthFlowTests.RegisterAndVerify(client, host, "xact.nonadmin@example.test");
        var studentTokens = await AuthFlowTests.Login(client, "xact.nonadmin@example.test", "Valid!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentTokens.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/xact/catalog/status")).StatusCode);

        // Create Admin user and check status
        var adminEmail = "xact.admin@example.test";
        await CreateAdminUserAsync(host.Services, adminEmail, "Admin!Pass123");
        var adminTokens = await AuthFlowTests.Login(client, adminEmail, "Admin!Pass123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminTokens.AccessToken);

        var statusResp = await client.GetAsync("/api/v1/xact/catalog/status");
        Assert.Equal(HttpStatusCode.OK, statusResp.StatusCode);
        var health = await statusResp.Content.ReadFromJsonAsync<XactSourceHealth>();
        Assert.NotNull(health);
        Assert.Equal("EXAM_MUNNODI", health.ProviderCode);
        Assert.Equal("PendingReview", health.PermissionStatus);
        Assert.False(health.IsExternalServiceReachable);
        Assert.Equal("Unconfigured", health.ServiceStatus);
    }

    internal static async Task<Guid> CreateAdminUserAsync(IServiceProvider services, string email, string password)
    {
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = email,
            UserName = email,
            FullName = "XACT Platform Admin",
            EmailConfirmed = true,
            IsActive = true
        };
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, UserRoles.Admin)).Succeeded);
        return user.Id;
    }

    internal static async Task<(ExternalQuestionSource Source, XactPastPaper Paper)> SeedApprovedBiologyCatalogAsync(
        IServiceProvider services,
        string medium,
        int questionCount = 2,
        string topicId = "BIO-CELL",
        string topicName = "Cell Biology",
        string keyPrefix = "FIXTURE-BIO")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var source = await db.ExternalQuestionSources.FirstOrDefaultAsync(s => s.ProviderCode == "EXAM_MUNNODI");
        if (source is null)
        {
            source = new ExternalQuestionSource
            {
                Id = Guid.NewGuid(),
                ProviderCode = "EXAM_MUNNODI",
                DisplayName = "Exam Munnodi (Synthetic Fixture)",
                IsActive = true,
                PermissionStatus = "Approved",
                PermissionReference = "FIXTURE-RIGHTS-001",
                PermissionReviewedAtUtc = DateTimeOffset.UtcNow,
                AllowedCachingPolicy = "SnapshotAllowed"
            };
            db.ExternalQuestionSources.Add(source);
        }
        else
        {
            source.IsActive = true;
            source.PermissionStatus = "Approved";
            source.PermissionReference = "FIXTURE-RIGHTS-001";
            source.PermissionReviewedAtUtc = DateTimeOffset.UtcNow;
            source.AllowedCachingPolicy = "SnapshotAllowed";
        }

        var shortMed = medium.Length >= 2 ? medium[..2].ToUpperInvariant() : medium.ToUpperInvariant();
        var paper = new XactPastPaper
        {
            Id = Guid.NewGuid(),
            ExternalQuestionSourceId = source.Id,
            PaperCode = $"BIO-2023-{shortMed}-{Guid.NewGuid().ToString("N")[..6]}",
            Title = $"G.C.E. A/L Biology 2023 ({medium})",
            SubjectId = BioSubjectId,
            Year = 2023,
            Medium = medium,
            ExpectedQuestionCount = questionCount,
            RightsStatus = "Approved",
            RightsReference = "PAPER-RIGHTS-2023",
            Attribution = "NIE / Fixture Synthetic Past Paper",
            IsActive = true
        };
        if (medium == "English" && !await db.XactPastPapers.AnyAsync(p => p.PaperCode == "BIO-2023-EN"))
        {
            paper.PaperCode = "BIO-2023-EN";
        }

        db.XactPastPapers.Add(paper);

        for (var i = 1; i <= questionCount; i++)
        {
            var concept = new XactQuestionConcept
            {
                Id = Guid.NewGuid(),
                ExternalQuestionSourceId = source.Id,
                PastPaperId = paper.Id,
                CanonicalQuestionKey = $"{keyPrefix}-{medium}-{i:000}-{Guid.NewGuid().ToString("N")[..4]}",
                SubjectId = BioSubjectId,
                TopicId = topicId,
                TopicName = topicName,
                SourcePaperYear = 2023,
                Difficulty = i % 2 == 1 ? "Medium" : "Hard",
                RightsStatus = "Approved",
                Attribution = "NIE / Fixture Synthetic Past Paper",
                IsActive = true
            };
            db.XactQuestionConcepts.Add(concept);

            var translation = new XactQuestionTranslation
            {
                Id = Guid.NewGuid(),
                QuestionConceptId = concept.Id,
                TranslationKey = $"TR-{concept.CanonicalQuestionKey}-V1",
                VersionNumber = 1,
                Medium = medium,
                Stem = $"Which organelle synthesizes ATP in eukaryotic cells ({medium} Q{i})?",
                OptionsJson = System.Text.Json.JsonSerializer.Serialize(new[]
                {
                    new XactOptionDto("opt-a", "Golgi apparatus"),
                    new XactOptionDto("opt-b", "Mitochondrion"),
                    new XactOptionDto("opt-c", "Lysosome"),
                    new XactOptionDto("opt-d", "Peroxisome")
                }),
                ApprovalStatus = "Approved",
                ApprovedBy = "academic-lead@urguru.test",
                ApprovedAtUtc = DateTimeOffset.UtcNow,
                IsActive = true
            };
            db.XactQuestionTranslations.Add(translation);

            var answerKey = new XactAnswerKeyVersion
            {
                Id = Guid.NewGuid(),
                QuestionTranslationId = translation.Id,
                AnswerKeyCode = $"AK-{translation.TranslationKey}-V1",
                VersionNumber = 1,
                CorrectOptionId = "opt-b",
                WrittenExplanation = $"Mitochondria perform oxidative phosphorylation (Q{i}).",
                ApprovalStatus = "Approved",
                ApprovedBy = "academic-lead@urguru.test",
                ApprovedAtUtc = DateTimeOffset.UtcNow,
                IsActive = true
            };
            db.XactAnswerKeyVersions.Add(answerKey);
        }

        await db.SaveChangesAsync();
        return (source, paper);
    }
}
