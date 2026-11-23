using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Safeguarding.Domain;

namespace URGuru.Modules.Safeguarding.Infrastructure;

public sealed class SafeguardingEntityConfigurations :
    IEntityTypeConfiguration<SupportCase>,
    IEntityTypeConfiguration<SupportCaseAction>
{
    public void Configure(EntityTypeBuilder<SupportCase> builder)
    {
        builder.ToTable("SupportCases", "safeguarding");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Subject)
            .HasMaxLength(300)
            .IsRequired();

        builder.Property(c => c.Description)
            .HasMaxLength(4000)
            .IsRequired();

        builder.Property(c => c.CaseType)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(c => c.Priority)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(c => c.Status)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.HasMany(c => c.Actions)
            .WithOne(a => a.SupportCase)
            .HasForeignKey(a => a.SupportCaseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => new { c.Status, c.Priority, c.CaseType });
        builder.HasIndex(c => c.ReporterUserId);
        builder.HasIndex(c => c.AssignedAdminId);
    }

    public void Configure(EntityTypeBuilder<SupportCaseAction> builder)
    {
        builder.ToTable("SupportCaseActions", "safeguarding");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.ActionType)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(a => a.Notes)
            .HasMaxLength(2000)
            .IsRequired();

        builder.HasIndex(a => a.SupportCaseId);
        builder.HasIndex(a => a.ActorUserId);
    }
}
