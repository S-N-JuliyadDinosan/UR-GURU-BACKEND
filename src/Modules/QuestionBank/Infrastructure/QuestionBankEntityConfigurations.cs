using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.QuestionBank.Domain;

namespace URGuru.Modules.QuestionBank.Infrastructure;

public sealed class QuestionBankEntityConfigurations :
    IEntityTypeConfiguration<ExternalQuestionSource>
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
}
