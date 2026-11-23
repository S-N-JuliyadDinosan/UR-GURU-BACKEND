using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class TeacherPaperItemConfiguration : IEntityTypeConfiguration<TeacherPaperItem>
{
    public void Configure(EntityTypeBuilder<TeacherPaperItem> b)
    {
        b.ToTable("TeacherPaperItem", "assessment");
        b.HasKey(e => e.TeacherPaperItemId);
        b.Property(e => e.TeacherPaperItemId).ValueGeneratedNever();
        b.Property(e => e.TeacherPaperItemId).HasColumnType("uniqueidentifier");
        b.Property(e => e.PaperVersionId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TranslationId).HasColumnType("uniqueidentifier");
        b.Property(e => e.AnswerKeyId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ItemOrder).HasColumnType("smallint");
        b.Property(e => e.Marks).HasColumnType("decimal(8,2)");
        b.Property(e => e.ContentSnapshotHash).HasColumnType("char(64)");
        b.HasOne<TeacherPaperVersion>().WithMany().HasForeignKey(e => e.PaperVersionId).OnDelete(DeleteBehavior.NoAction);
    }
}
