using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Payouts.Domain;

namespace URGuru.Modules.Payouts.Infrastructure;

public sealed class PayoutsEntityConfigurations :
    IEntityTypeConfiguration<TeacherEarning>,
    IEntityTypeConfiguration<TeacherPayout>,
    IEntityTypeConfiguration<FinancialLedgerEntry>
{
    public void Configure(EntityTypeBuilder<TeacherEarning> builder)
    {
        builder.ToTable("TeacherEarnings", "payouts");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.EligibleCompletedHours).HasPrecision(18, 2).IsRequired();
        builder.Property(e => e.GrossAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(e => e.CommissionAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(e => e.NetAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(50).IsRequired();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_TeacherEarnings_Gross", "[GrossAmount] >= 0");
            t.HasCheckConstraint("CK_TeacherEarnings_Commission", "[CommissionAmount] >= 0");
            t.HasCheckConstraint("CK_TeacherEarnings_Net", "[NetAmount] >= 0");
        });

        builder.HasIndex(e => new { e.TeacherProfileId, e.BatchId });
        builder.HasIndex(e => e.Status);
        builder.HasIndex(e => e.OrderId)
            .IsUnique()
            .HasFilter("[OrderId] IS NOT NULL");
    }

    public void Configure(EntityTypeBuilder<TeacherPayout> builder)
    {
        builder.ToTable("TeacherPayouts", "payouts");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(p => p.CurrencyCode).HasMaxLength(10).IsRequired().HasDefaultValue("LKR");
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(p => p.BankReference).HasMaxLength(100);
        builder.Property(p => p.IdempotencyKey).HasMaxLength(100);
        builder.Property(p => p.Reason).HasMaxLength(500);
        builder.Property(p => p.RowVersion).IsRowVersion();

        builder.ToTable(t => t.HasCheckConstraint("CK_TeacherPayouts_Amount", "[Amount] > 0"));

        builder.HasIndex(p => new { p.TeacherProfileId, p.Status });
        builder.HasIndex(p => p.IdempotencyKey)
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL");
    }

    public void Configure(EntityTypeBuilder<FinancialLedgerEntry> builder)
    {
        builder.ToTable("FinancialLedgerEntries", "payouts");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.AccountCode).HasMaxLength(50).IsRequired();
        builder.Property(l => l.DebitAmount).HasPrecision(18, 2).IsRequired().HasDefaultValue(0);
        builder.Property(l => l.CreditAmount).HasPrecision(18, 2).IsRequired().HasDefaultValue(0);
        builder.Property(l => l.CurrencyCode).HasMaxLength(10).IsRequired().HasDefaultValue("LKR");
        builder.Property(l => l.SourceType).HasMaxLength(50).IsRequired();
        builder.Property(l => l.Description).HasMaxLength(500);
        builder.Property(l => l.EntryType).IsRequired();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Ledger_Debit", "[DebitAmount] >= 0");
            t.HasCheckConstraint("CK_Ledger_Credit", "[CreditAmount] >= 0");
        });

        builder.HasIndex(l => l.TransactionGroupId);
        builder.HasIndex(l => l.RelatedTransactionGroupId);
        builder.HasIndex(l => l.RelatedOrderId);
        builder.HasIndex(l => l.AccountCode);
        builder.HasIndex(l => l.CreatedAtUtc);
        builder.HasIndex(l => new { l.SourceType, l.SourceId });
    }
}
