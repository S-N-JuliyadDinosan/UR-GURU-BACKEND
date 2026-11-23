using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain.Entities;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence.Configurations;

internal sealed class CanonicalOptionConfiguration : IEntityTypeConfiguration<CanonicalOption>
{
    public void Configure(EntityTypeBuilder<CanonicalOption> b)
    {
        b.ToTable("CanonicalOption", "questionbank");
        b.HasKey(e => e.CanonicalOptionId);
        b.Property(e => e.CanonicalOptionId).ValueGeneratedNever();
        b.Property(e => e.CanonicalOptionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.QuestionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OptionKey).HasColumnType("nvarchar(8)");
        b.Property(e => e.IsActive).HasColumnType("bit");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.HasIndex(e => new { e.QuestionId, e.OptionKey }).IsUnique();
        b.HasOne<QuestionConcept>().WithMany().HasForeignKey(e => e.QuestionId).OnDelete(DeleteBehavior.NoAction);
    }
}
