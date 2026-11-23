using Microsoft.EntityFrameworkCore;
using URGuru.Modules.QuestionBank.Domain.Entities;
using URGuru.Modules.QuestionBank.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence;

public sealed class QuestionBankDbContext(DbContextOptions<QuestionBankDbContext> options) : DbContext(options)
{
    public DbSet<PaperSource> PaperSource => Set<PaperSource>();
    public DbSet<QuestionConcept> QuestionConcept => Set<QuestionConcept>();
    public DbSet<CanonicalOption> CanonicalOption => Set<CanonicalOption>();
    public DbSet<QuestionTranslation> QuestionTranslation => Set<QuestionTranslation>();
    public DbSet<TranslatedOption> TranslatedOption => Set<TranslatedOption>();
    public DbSet<QuestionMedia> QuestionMedia => Set<QuestionMedia>();
    public DbSet<AnswerKeyVersion> AnswerKeyVersion => Set<AnswerKeyVersion>();
    public DbSet<ExplanationText> ExplanationText => Set<ExplanationText>();
    public DbSet<ContentReviewEvent> ContentReviewEvent => Set<ContentReviewEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("questionbank");
        modelBuilder.ApplyConfiguration(new PaperSourceConfiguration());
        modelBuilder.ApplyConfiguration(new QuestionConceptConfiguration());
        modelBuilder.ApplyConfiguration(new CanonicalOptionConfiguration());
        modelBuilder.ApplyConfiguration(new QuestionTranslationConfiguration());
        modelBuilder.ApplyConfiguration(new TranslatedOptionConfiguration());
        modelBuilder.ApplyConfiguration(new QuestionMediaConfiguration());
        modelBuilder.ApplyConfiguration(new AnswerKeyVersionConfiguration());
        modelBuilder.ApplyConfiguration(new ExplanationTextConfiguration());
        modelBuilder.ApplyConfiguration(new ContentReviewEventConfiguration());
    }
}
