using Microsoft.EntityFrameworkCore;
using URGuru.Modules.Commerce.Domain.Entities;
using URGuru.Modules.Commerce.Infrastructure.Persistence.Configurations;

namespace URGuru.Modules.Commerce.Infrastructure.Persistence;

public sealed class CommerceDbContext(DbContextOptions<CommerceDbContext> options) : DbContext(options)
{
    public DbSet<Offer> Offer => Set<Offer>();
    public DbSet<OfferClassBatch> OfferClassBatch => Set<OfferClassBatch>();
    public DbSet<XactPackage> XactPackage => Set<XactPackage>();
    public DbSet<OfferXactPackage> OfferXactPackage => Set<OfferXactPackage>();
    public DbSet<OrderHeader> OrderHeader => Set<OrderHeader>();
    public DbSet<OrderItem> OrderItem => Set<OrderItem>();
    public DbSet<PaymentAttempt> PaymentAttempt => Set<PaymentAttempt>();
    public DbSet<PaymentWebhookEvent> PaymentWebhookEvent => Set<PaymentWebhookEvent>();
    public DbSet<Entitlement> Entitlement => Set<Entitlement>();
    public DbSet<Refund> Refund => Set<Refund>();
    public DbSet<LedgerTransaction> LedgerTransaction => Set<LedgerTransaction>();
    public DbSet<LedgerEntry> LedgerEntry => Set<LedgerEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("commerce");
        modelBuilder.ApplyConfiguration(new OfferConfiguration());
        modelBuilder.ApplyConfiguration(new OfferClassBatchConfiguration());
        modelBuilder.ApplyConfiguration(new XactPackageConfiguration());
        modelBuilder.ApplyConfiguration(new OfferXactPackageConfiguration());
        modelBuilder.ApplyConfiguration(new OrderHeaderConfiguration());
        modelBuilder.ApplyConfiguration(new OrderItemConfiguration());
        modelBuilder.ApplyConfiguration(new PaymentAttemptConfiguration());
        modelBuilder.ApplyConfiguration(new PaymentWebhookEventConfiguration());
        modelBuilder.ApplyConfiguration(new EntitlementConfiguration());
        modelBuilder.ApplyConfiguration(new RefundConfiguration());
        modelBuilder.ApplyConfiguration(new LedgerTransactionConfiguration());
        modelBuilder.ApplyConfiguration(new LedgerEntryConfiguration());
    }
}
