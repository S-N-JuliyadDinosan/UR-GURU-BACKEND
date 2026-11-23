using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class PaymentWebhookEventConfiguration : IEntityTypeConfiguration<PaymentWebhookEvent>
{
    public void Configure(EntityTypeBuilder<PaymentWebhookEvent> b)
    {
        b.ToTable("PaymentWebhookEvent", "commerce");
        b.HasKey(e => e.WebhookId);
        b.Property(e => e.WebhookId).ValueGeneratedNever();
        b.Property(e => e.WebhookId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Provider).HasColumnType("nvarchar(40)");
        b.Property(e => e.ProviderEventId).HasColumnType("nvarchar(120)");
        b.Property(e => e.PaymentAttemptId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Verified).HasColumnType("bit");
        b.Property(e => e.ReceivedAt).HasColumnType("datetime");
        b.Property(e => e.EventStatus).HasColumnType("nvarchar(24)");
        b.Property(e => e.PayloadHash).HasColumnType("char(64)");
        b.Property(e => e.SignatureVerifiedAt).HasColumnType("datetime");
        b.Property(e => e.ProcessedAt).HasColumnType("datetime");
        b.Property(e => e.FailureReasonCode).HasColumnType("nvarchar(48)");
        b.HasIndex(e => new { e.Provider, e.ProviderEventId }).IsUnique();
        b.HasOne<PaymentAttempt>().WithMany().HasForeignKey(e => e.PaymentAttemptId).OnDelete(DeleteBehavior.NoAction);
    }
}
