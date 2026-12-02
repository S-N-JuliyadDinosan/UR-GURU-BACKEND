using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain;

namespace URGuru.Modules.Commerce.Infrastructure;

public sealed class CommerceEntityConfigurations :
    IEntityTypeConfiguration<PricingPolicy>,
    IEntityTypeConfiguration<Order>,
    IEntityTypeConfiguration<Payment>,
    IEntityTypeConfiguration<PaymentEvent>,
    IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<PricingPolicy> builder)
    {
        builder.ToTable("PricingPolicies", "commerce");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.HourlyRate).HasPrecision(18, 2).IsRequired();
        builder.Property(p => p.CommissionPercentage).HasPrecision(5, 2).IsRequired();
        builder.Property(p => p.MaximumBatchCapacity).IsRequired().HasDefaultValue(20);
        builder.Property(p => p.IsActive).IsRequired().HasDefaultValue(true);

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_PricingPolicies_HourlyRate", "[HourlyRate] >= 0");
            t.HasCheckConstraint("CK_PricingPolicies_Commission", "[CommissionPercentage] BETWEEN 0 AND 100");
            t.HasCheckConstraint("CK_PricingPolicies_Capacity", "[MaximumBatchCapacity] BETWEEN 1 AND 20");
        });

        builder.HasIndex(p => new { p.IsActive, p.EffectiveFromUtc });
        builder.HasIndex(p => p.CreatedByAdminId);
    }

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders", "commerce");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.HourlyRateSnapshot).HasPrecision(18, 2).IsRequired();
        builder.Property(o => o.BillableHoursSnapshot).HasPrecision(18, 2).IsRequired();
        builder.Property(o => o.TotalSessionsSnapshot).IsRequired().HasDefaultValue(0);
        builder.Property(o => o.SubtotalAmount).HasPrecision(18, 2).IsRequired().HasDefaultValue(0m);
        builder.Property(o => o.PlatformFeeAmount).HasPrecision(18, 2).IsRequired().HasDefaultValue(0m);
        builder.Property(o => o.TaxAmount).HasPrecision(18, 2).IsRequired().HasDefaultValue(0m);
        builder.Property(o => o.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(o => o.CurrencyCode).HasMaxLength(10).IsRequired().HasDefaultValue("LKR");
        builder.Property(o => o.ClassTitleSnapshot).HasMaxLength(200);
        builder.Property(o => o.BatchNameSnapshot).HasMaxLength(100);
        builder.Property(o => o.RefundTermsSnapshot).HasMaxLength(1000);
        builder.Property(o => o.ReconciliationReason).HasMaxLength(500);
        builder.Property(o => o.ClientRequestId).HasMaxLength(100);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(o => o.RowVersion).IsRowVersion();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Orders_Amount", "[Amount] >= 0");
            t.HasCheckConstraint("CK_Orders_Subtotal", "[SubtotalAmount] >= 0");
            t.HasCheckConstraint("CK_Orders_PlatformFee", "[PlatformFeeAmount] >= 0");
            t.HasCheckConstraint("CK_Orders_Tax", "[TaxAmount] >= 0");
        });

        builder.HasOne(o => o.PricingPolicy)
            .WithMany()
            .HasForeignKey(o => o.PricingPolicyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(o => o.Payments)
            .WithOne(p => p.Order)
            .HasForeignKey(p => p.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(o => o.Refunds)
            .WithOne(r => r.Order)
            .HasForeignKey(r => r.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(o => new { o.StudentId, o.BatchId });
        builder.HasIndex(o => o.Status);
        builder.HasIndex(o => new { o.StudentId, o.ClientRequestId })
            .IsUnique()
            .HasFilter("[ClientRequestId] IS NOT NULL");
    }

    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments", "commerce");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.ProviderName).HasMaxLength(50).IsRequired().HasDefaultValue("PayHere");
        builder.Property(p => p.ProviderTransactionId).HasMaxLength(100).IsRequired();
        builder.Property(p => p.ProviderMethod).HasMaxLength(50);
        builder.Property(p => p.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(p => p.CurrencyCode).HasMaxLength(10).IsRequired().HasDefaultValue("LKR");
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(p => p.StatusMessage).HasMaxLength(500);
        builder.Property(p => p.IdempotencyKey).HasMaxLength(100);
        builder.Property(p => p.RowVersion).IsRowVersion();

        builder.ToTable(t => t.HasCheckConstraint("CK_Payments_Amount", "[Amount] >= 0"));

        builder.HasMany(p => p.PaymentEvents)
            .WithOne(e => e.Payment)
            .HasForeignKey(e => e.PaymentId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(p => p.Refunds)
            .WithOne(r => r.Payment)
            .HasForeignKey(r => r.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.ProviderName, p.ProviderTransactionId });
        builder.HasIndex(p => p.OrderId);
        builder.HasIndex(p => p.Status);
        builder.HasIndex(p => new { p.OrderId, p.IdempotencyKey })
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL");
    }

    public void Configure(EntityTypeBuilder<PaymentEvent> builder)
    {
        builder.ToTable("PaymentEvents", "commerce");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.ProviderName).HasMaxLength(50).IsRequired();
        builder.Property(e => e.ProviderEventId).HasMaxLength(100).IsRequired();
        builder.Property(e => e.EventType).HasMaxLength(100).IsRequired();
        builder.Property(e => e.DiagnosticMessage).HasMaxLength(500);
        builder.Property(e => e.ProcessingStatus).HasConversion<string>().HasMaxLength(50).IsRequired();

        builder.HasIndex(e => new { e.ProviderName, e.ProviderEventId }).IsUnique();
        builder.HasIndex(e => e.ProcessingStatus);
        builder.HasIndex(e => e.OrderId);
    }

    public void Configure(EntityTypeBuilder<Refund> builder)
    {
        builder.ToTable("Refunds", "commerce");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Reason).HasMaxLength(500).IsRequired();
        builder.Property(r => r.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(r => r.ExternalReference).HasMaxLength(100);
        builder.Property(r => r.ReviewReason).HasMaxLength(500);
        builder.Property(r => r.ActualRefundedAmount).HasPrecision(18, 2);
        builder.Property(r => r.CurrencyCode).HasMaxLength(10);
        builder.Property(r => r.RowVersion).IsRowVersion();

        builder.ToTable(t => t.HasCheckConstraint("CK_Refunds_Amount", "[Amount] > 0"));

        builder.HasIndex(r => r.OrderId);
        builder.HasIndex(r => r.PaymentId);
        builder.HasIndex(r => r.Status);
        builder.HasIndex(r => r.ExternalReference)
            .IsUnique()
            .HasFilter("[ExternalReference] IS NOT NULL");
    }
}
