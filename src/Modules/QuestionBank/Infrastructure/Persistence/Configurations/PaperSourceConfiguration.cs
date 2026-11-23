using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain.Entities;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence.Configurations;

internal sealed class PaperSourceConfiguration : IEntityTypeConfiguration<PaperSource>
{
    public void Configure(EntityTypeBuilder<PaperSource> b)
    {
        b.ToTable("PaperSource", "questionbank");
        b.HasKey(e => e.PaperSourceId);
        b.Property(e => e.PaperSourceId).ValueGeneratedNever();
        b.Property(e => e.PaperSourceId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ExamYear).HasColumnType("int");
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.MediumCode).HasColumnType("nvarchar(8)");
        b.Property(e => e.RightsStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.Attribution).HasColumnType("nvarchar(250)");
        b.Property(e => e.PaperCode).HasColumnType("nvarchar(48)");
        b.Property(e => e.PaperType).HasColumnType("nvarchar(32)");
        b.Property(e => e.SourceDocumentRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.RightsEvidenceRef).HasColumnType("nvarchar(256)");
        b.Property(e => e.RightsVerifiedAt).HasColumnType("datetime");
        b.Property(e => e.ImportBatchRef).HasColumnType("nvarchar(160)");
    }
}
