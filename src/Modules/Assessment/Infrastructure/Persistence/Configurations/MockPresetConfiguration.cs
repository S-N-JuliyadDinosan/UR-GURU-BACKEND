using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Assessment.Domain.Entities;

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Configurations;

internal sealed class MockPresetConfiguration : IEntityTypeConfiguration<MockPreset>
{
    public void Configure(EntityTypeBuilder<MockPreset> b)
    {
        b.ToTable("MockPreset", "assessment");
        b.HasKey(e => e.PresetId);
        b.Property(e => e.PresetId).ValueGeneratedNever();
        b.Property(e => e.PresetId).HasColumnType("uniqueidentifier");
        b.Property(e => e.SubjectId).HasColumnType("uniqueidentifier");
        b.Property(e => e.QuestionCount).HasColumnType("int");
        b.Property(e => e.DurationMinutes).HasColumnType("int");
        b.Property(e => e.DifficultyPolicy).HasColumnType("nvarchar(60)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.DisplayName).HasColumnType("nvarchar(150)");
        b.Property(e => e.RetakeLimit).HasColumnType("int");
        b.Property(e => e.MarksPerCorrect).HasColumnType("decimal(8,2)");
        b.Property(e => e.MarksPerIncorrect).HasColumnType("decimal(8,2)");
        b.Property(e => e.PublishedAt).HasColumnType("datetime");
    }
}
