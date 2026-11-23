using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain.Entities;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence.Configurations;

internal sealed class AnswerKeyVersionConfiguration : IEntityTypeConfiguration<AnswerKeyVersion>
{
    public void Configure(EntityTypeBuilder<AnswerKeyVersion> b)
    {
        b.ToTable("AnswerKeyVersion", "questionbank");
        b.HasKey(e => e.AnswerKeyId);
        b.Property(e => e.AnswerKeyId).ValueGeneratedNever();
        b.Property(e => e.AnswerKeyId).HasColumnType("uniqueidentifier");
        b.Property(e => e.QuestionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.CorrectCanonicalOptionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.VersionNo).HasColumnType("int");
        b.Property(e => e.ApprovedByUserId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.ApprovedAt).HasColumnType("datetime");
        b.Property(e => e.JustificationRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.IsCurrent).HasColumnType("bit");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.HasIndex(e => new { e.QuestionId, e.VersionNo }).IsUnique();
        b.HasOne<QuestionConcept>().WithMany().HasForeignKey(e => e.QuestionId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<CanonicalOption>().WithMany().HasForeignKey(e => e.CorrectCanonicalOptionId).OnDelete(DeleteBehavior.NoAction);
    }
}
