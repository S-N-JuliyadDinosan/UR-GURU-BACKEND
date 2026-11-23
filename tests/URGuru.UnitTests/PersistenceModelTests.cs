using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Identity.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Infrastructure.Persistence;
using URGuru.Modules.Catalog.Infrastructure.Persistence;
using URGuru.Modules.Classes.Infrastructure.Persistence;
using URGuru.Modules.LiveSessions.Infrastructure.Persistence;
using URGuru.Modules.LearningResources.Infrastructure.Persistence;
using URGuru.Modules.QuestionBank.Infrastructure.Persistence;
using URGuru.Modules.Assessment.Infrastructure.Persistence;
using URGuru.Modules.Media.Infrastructure.Persistence;
using URGuru.Modules.Commerce.Infrastructure.Persistence;
using URGuru.Modules.Payouts.Infrastructure.Persistence;
using URGuru.Modules.Notifications.Infrastructure.Persistence;
using URGuru.Modules.Safeguarding.Infrastructure.Persistence;
using URGuru.Modules.AuditReporting.Infrastructure.Persistence;
using Xunit;

namespace URGuru.UnitTests;

public sealed class PersistenceModelTests
{
    [Fact]
    public void ModuleModelsMatchReconciledErdCountsAndOwnership()
    {
        using var identity = new IdentityDbContextFactory().CreateDbContext([]);
        using var profiles = new ProfilesDbContextFactory().CreateDbContext([]);
        using var catalog = new CatalogDbContextFactory().CreateDbContext([]);
        using var classes = new ClassesDbContextFactory().CreateDbContext([]);
        using var liveSessions = new LiveSessionsDbContextFactory().CreateDbContext([]);
        using var resources = new LearningResourcesDbContextFactory().CreateDbContext([]);
        using var questions = new QuestionBankDbContextFactory().CreateDbContext([]);
        using var assessment = new AssessmentDbContextFactory().CreateDbContext([]);
        using var media = new MediaDbContextFactory().CreateDbContext([]);
        using var commerce = new CommerceDbContextFactory().CreateDbContext([]);
        using var payouts = new PayoutsDbContextFactory().CreateDbContext([]);
        using var notifications = new NotificationsDbContextFactory().CreateDbContext([]);
        using var safeguarding = new SafeguardingDbContextFactory().CreateDbContext([]);
        using var audit = new AuditReportingDbContextFactory().CreateDbContext([]);
        DbContext[] contexts = [identity, profiles, catalog, classes, liveSessions, resources,
            questions, assessment, media, commerce, payouts, notifications, safeguarding, audit];

        var entities = contexts.SelectMany(c => c.Model.GetEntityTypes()).ToArray();
        var authSupport = new HashSet<string> { "AuthSession", "AuthChallenge", "MfaCredential", "MfaRecoveryCode", "AuditReason", "StudentLearningPreference", "VerificationEvidence" };
        var erdEntities = entities.Where(e => !authSupport.Contains(e.ClrType.Name)).ToArray();
        Assert.Equal(78, entities.Length);
        Assert.Equal(71, erdEntities.Length);
        Assert.Equal(703, erdEntities.Sum(e => e.GetProperties().Count()));
        Assert.Equal(62, erdEntities.Sum(e => e.GetForeignKeys().Count()));
        Assert.Equal(25, erdEntities.Sum(e => e.GetIndexes().Count(i => i.IsUnique)));
        Assert.Equal(78, entities.Select(e => (e.GetSchema(), e.GetTableName())).Distinct().Count());
        Assert.All(entities, e => Assert.NotNull(e.FindPrimaryKey()));
        Assert.All(entities.SelectMany(e => e.GetForeignKeys()),
            fk => Assert.Equal(DeleteBehavior.NoAction, fk.DeleteBehavior));
        Assert.Contains(entities, e => e.ClrType.Name == "StudentSubject");
        Assert.Contains(entities, e => e.ClrType.Name == "DemoVideo");
        Assert.DoesNotContain(entities, e => e.ClrType.Name == "TrialBooking");
        foreach (var context in contexts)
        {
            var schema = context.GetType().Name.Replace("DbContext", "").ToLowerInvariant();
            Assert.All(context.Model.GetEntityTypes(), e => Assert.Equal(schema, e.GetSchema()));
        }
    }
}
