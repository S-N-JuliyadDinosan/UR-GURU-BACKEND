using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Commerce.Domain.Entities;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

internal sealed class PaymentAttemptConfiguration : IEntityTypeConfiguration<PaymentAttempt>
{
    public void Configure(EntityTypeBuilder<PaymentAttempt> b)
    {
        b.ToTable("PaymentAttempt", "commerce");
        b.HasKey(e => e.PaymentAttemptId);
        b.Property(e => e.PaymentAttemptId).ValueGeneratedNever();
        b.Property(e => e.PaymentAttemptId).HasColumnType("uniqueidentifier");
        b.Property(e => e.OrderId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Provider).HasColumnType("nvarchar(40)");
        b.Property(e => e.ProviderRef).HasColumnType("nvarchar(120)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.Amount).HasColumnType("decimal(18,2)");
        b.Property(e => e.Currency).HasColumnType("nvarchar(3)");
        b.Property(e => e.MethodCode).HasColumnType("nvarchar(40)");
        b.Property(e => e.InitiatedAt).HasColumnType("datetime");
        b.Property(e => e.VerifiedAt).HasColumnType("datetime");
        b.Property(e => e.FailureCode).HasColumnType("nvarchar(48)");
        b.Property(e => e.IdempotencyKey).HasColumnType("nvarchar(120)");
        b.HasOne<OrderHeader>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.NoAction);
    }
}
