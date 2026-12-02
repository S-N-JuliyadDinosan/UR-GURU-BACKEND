using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain;

namespace URGuru.Modules.QuestionBank.Infrastructure;

public sealed class QuestionBankEntityConfigurations :
    IEntityTypeConfiguration<ExternalQuestionSource>,
    IEntityTypeConfiguration<XactPastPaper>,
    IEntityTypeConfiguration<XactQuestionConcept>,
    IEntityTypeConfiguration<XactQuestionTranslation>,
    IEntityTypeConfiguration<XactAnswerKeyVersion>
{
    public void Configure(EntityTypeBuilder<ExternalQuestionSource> builder)
    {
        builder.ToTable("ExternalQuestionSources", "xact");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.ProviderCode).HasMaxLength(50).IsRequired();
        builder.Property(s => s.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(s => s.PermissionStatus).HasMaxLength(50).IsRequired();
        builder.Property(s => s.PermissionReference).HasMaxLength(200);
        builder.Property(s => s.AllowedCachingPolicy).HasMaxLength(50).IsRequired();

        builder.HasIndex(s => s.ProviderCode).IsUnique();
    }

    public void Configure(EntityTypeBuilder<XactPastPaper> builder)
    {
        builder.ToTable("XactPastPapers", "xact");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.PaperCode).HasMaxLength(100).IsRequired();
        builder.Property(p => p.Title).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Medium).HasMaxLength(50).IsRequired();
        builder.Property(p => p.RightsStatus).HasMaxLength(50).IsRequired();
        builder.Property(p => p.RightsReference).HasMaxLength(200);
        builder.Property(p => p.Attribution).HasMaxLength(300).IsRequired();

        builder.HasOne(p => p.Source)
            .WithMany(s => s.PastPapers)
            .HasForeignKey(p => p.ExternalQuestionSourceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.ExternalQuestionSourceId, p.PaperCode }).IsUnique();
        builder.HasIndex(p => new { p.SubjectId, p.Year, p.Medium, p.RightsStatus });
    }

    public void Configure(EntityTypeBuilder<XactQuestionConcept> builder)
    {
        builder.ToTable("XactQuestionConcepts", "xact");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.CanonicalQuestionKey).HasMaxLength(100).IsRequired();
        builder.Property(c => c.TopicId).HasMaxLength(100).IsRequired();
        builder.Property(c => c.TopicName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Difficulty).HasMaxLength(30);
        builder.Property(c => c.RightsStatus).HasMaxLength(50).IsRequired();
        builder.Property(c => c.Attribution).HasMaxLength(300).IsRequired();

        builder.HasOne(c => c.Source)
            .WithMany(s => s.Concepts)
            .HasForeignKey(c => c.ExternalQuestionSourceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.PastPaper)
            .WithMany(p => p.Concepts)
            .HasForeignKey(c => c.PastPaperId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => new { c.ExternalQuestionSourceId, c.CanonicalQuestionKey }).IsUnique();
        builder.HasIndex(c => new { c.SubjectId, c.TopicId, c.RightsStatus, c.IsActive });
    }

    public void Configure(EntityTypeBuilder<XactQuestionTranslation> builder)
    {
        builder.ToTable("XactQuestionTranslations", "xact");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.TranslationKey).HasMaxLength(100).IsRequired();
        builder.Property(t => t.Medium).HasMaxLength(50).IsRequired();
        builder.Property(t => t.Stem).IsRequired();
        builder.Property(t => t.OptionsJson).IsRequired();
        builder.Property(t => t.ApprovalStatus).HasMaxLength(50).IsRequired();
        builder.Property(t => t.ApprovedBy).HasMaxLength(200);

        builder.HasOne(t => t.QuestionConcept)
            .WithMany(c => c.Translations)
            .HasForeignKey(t => t.QuestionConceptId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(t => new { t.QuestionConceptId, t.Medium, t.VersionNumber }).IsUnique();
        builder.HasIndex(t => new { t.Medium, t.ApprovalStatus, t.IsActive });
    }

    public void Configure(EntityTypeBuilder<XactAnswerKeyVersion> builder)
    {
        builder.ToTable("XactAnswerKeyVersions", "xact");
        builder.HasKey(k => k.Id);
        builder.Property(k => k.AnswerKeyCode).HasMaxLength(100).IsRequired();
        builder.Property(k => k.CorrectOptionId).HasMaxLength(100).IsRequired();
        builder.Property(k => k.ExplanationVideoReference).HasMaxLength(500);
        builder.Property(k => k.ApprovalStatus).HasMaxLength(50).IsRequired();
        builder.Property(k => k.ApprovedBy).HasMaxLength(200);

        builder.HasOne(k => k.QuestionTranslation)
            .WithMany(t => t.AnswerKeys)
            .HasForeignKey(k => k.QuestionTranslationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(k => new { k.QuestionTranslationId, k.VersionNumber }).IsUnique();
        builder.HasIndex(k => new { k.QuestionTranslationId, k.ApprovalStatus, k.IsActive });
    }
}
