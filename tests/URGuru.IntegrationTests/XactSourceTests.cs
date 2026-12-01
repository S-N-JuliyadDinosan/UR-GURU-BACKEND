using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Persistence;
using URGuru.Api.Xact;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Identity.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class XactSourceTests
{
    private static readonly Guid BioStreamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid BiologyId = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid ChemistryId = Guid.Parse("66666666-6666-6666-6666-666666666662");

    private static async Task SeedCurriculumAsync(AuthFlowTests.AuthHost host)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

        var syllabus = await db.SyllabusVersions.FirstOrDefaultAsync(s => s.SubjectId == BiologyId);
        if (syllabus == null)
        {
            syllabus = new SyllabusVersion
            {
                Id = Guid.NewGuid(),
                SubjectId = BiologyId,
                VersionName = "2019 Revised Biology Syllabus",
                EffectiveYear = 2019,
                IsCurrent = true
            };
            db.SyllabusVersions.Add(syllabus);
            db.Topics.AddRange(
                new Topic { Id = Guid.NewGuid(), SyllabusVersionId = syllabus.Id, Name = "Cell Biology", UnitNumber = 1, OrderIndex = 1 },
                new Topic { Id = Guid.NewGuid(), SyllabusVersionId = syllabus.Id, Name = "Genetics & Evolution", UnitNumber = 2, OrderIndex = 2 }
            );
            await db.SaveChangesAsync();
        }
    }

    private static async Task<string> RegisterAndLoginAsync(HttpClient client, AuthFlowTests.AuthHost host, string email, string role = UserRoles.Student)
    {
        await AuthFlowTests.RegisterAndVerify(client, host, email);

        if (role != UserRoles.Student)
        {
            using var scope = host.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            if (user != null && !await userManager.IsInRoleAsync(user, role))
            {
                await userManager.AddToRoleAsync(user, role);
            }
        }

        var loginRes = await AuthFlowTests.Login(client, email, "Valid!Pass123");
        return loginRes.AccessToken;
    }

    [Fact]
    public async Task Xact_endpoints_require_authentication()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // Unauthenticated calls must return 401
        var papersRes = await client.GetAsync("/api/v1/xact/catalog/papers");
        Assert.Equal(HttpStatusCode.Unauthorized, papersRes.StatusCode);

        var topicsRes = await client.GetAsync("/api/v1/xact/catalog/topics");
        Assert.Equal(HttpStatusCode.Unauthorized, topicsRes.StatusCode);

        var questionsRes = await client.GetAsync("/api/v1/xact/catalog/questions?topicId=TOPIC-BIO-01");
        Assert.Equal(HttpStatusCode.Unauthorized, questionsRes.StatusCode);

        var statusRes = await client.GetAsync("/api/v1/xact/catalog/status");
        Assert.Equal(HttpStatusCode.Unauthorized, statusRes.StatusCode);
    }

    [Fact]
    public async Task Status_endpoint_requires_admin_role()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // Student token should be forbidden (403)
        var studentToken = await RegisterAndLoginAsync(client, host, "xact-student@example.test", UserRoles.Student);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var forbiddenRes = await client.GetAsync("/api/v1/xact/catalog/status");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRes.StatusCode);

        // Admin token should succeed (200)
        var adminToken = await RegisterAndLoginAsync(client, host, "xact-admin@example.test", UserRoles.Admin);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var okRes = await client.GetAsync("/api/v1/xact/catalog/status");
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);

        var health = await okRes.Content.ReadFromJsonAsync<XactSourceHealth>();
        Assert.NotNull(health);
        Assert.Equal("EXAM_MUNNODI", health.ProviderCode);
        Assert.Equal("Exam Munnodi External Question Provider", health.DisplayName);
        Assert.True(health.IsActive);
        Assert.Equal("ReferenceOnly", health.AllowedCachingPolicy);
        Assert.NotNull(health.ServiceStatus);
    }

    [Fact]
    public async Task Papers_endpoint_lists_five_year_papers_with_filters()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterAndLoginAsync(client, host, "student-papers@example.test", UserRoles.Student);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Get all papers
        var res = await client.GetAsync("/api/v1/xact/catalog/papers");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var papers = await res.Content.ReadFromJsonAsync<List<XactPaperSummary>>();
        Assert.NotNull(papers);
        Assert.NotEmpty(papers);

        // Filter by subject and year
        var filteredRes = await client.GetAsync("/api/v1/xact/catalog/papers?subject=BIO&year=2024&medium=Tamil");
        Assert.Equal(HttpStatusCode.OK, filteredRes.StatusCode);

        var filteredPapers = await filteredRes.Content.ReadFromJsonAsync<List<XactPaperSummary>>();
        Assert.NotNull(filteredPapers);
        Assert.Single(filteredPapers);

        var paper = filteredPapers[0];
        Assert.Equal("BIO", paper.SubjectCode);
        Assert.Equal(2024, paper.Year);
        Assert.Equal("Tamil", paper.Medium);
        Assert.Equal("EXAM_MUNNODI", paper.SourceProvider);
        Assert.Equal("Approved", paper.ContentRightsStatus);
        Assert.Equal(50, paper.TotalQuestions);
    }

    [Fact]
    public async Task Topics_endpoint_exposes_metadata_and_question_counts()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await CurriculumTests.Seed(host);

        var token = await RegisterAndLoginAsync(client, host, "student-topics@example.test", UserRoles.Student);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var res = await client.GetAsync("/api/v1/xact/catalog/topics?subject=Biology");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var topics = await res.Content.ReadFromJsonAsync<List<XactTopicSummary>>();
        Assert.NotNull(topics);
        Assert.NotEmpty(topics);

        foreach (var t in topics)
        {
            Assert.Equal("BIO", t.SubjectCode);
            Assert.True(t.AvailableQuestionCount > 0);
            Assert.Equal("EXAM_MUNNODI", t.SourceProvider);
        }
    }

    [Fact]
    public async Task Questions_endpoint_validates_topic_and_protects_answers()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var token = await RegisterAndLoginAsync(client, host, "student-questions@example.test", UserRoles.Student);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Missing topicId returns 400 Bad Request
        var badRes = await client.GetAsync("/api/v1/xact/catalog/questions");
        Assert.Equal(HttpStatusCode.BadRequest, badRes.StatusCode);

        // Valid topicId returns normalized question previews
        var okRes = await client.GetAsync("/api/v1/xact/catalog/questions?topicId=TOPIC-BIO-01&limit=5");
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);

        var questions = await okRes.Content.ReadFromJsonAsync<List<XactQuestionPreview>>();
        Assert.NotNull(questions);
        Assert.Equal(5, questions.Count);

        foreach (var q in questions)
        {
            Assert.StartsWith("EM-Q-TOPIC-BIO-01-", q.QuestionId);
            Assert.NotEmpty(q.Stem);
            Assert.Equal(5, q.Options.Count);
            Assert.Equal(5, q.OptionCount);
            Assert.True(q.HasExplanationAvailable);
            Assert.Equal("EXAM_MUNNODI", q.SourceProvider);
        }
    }
}
