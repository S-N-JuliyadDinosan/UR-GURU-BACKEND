using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Classes.Domain.Entities;

namespace URGuru.Modules.Classes.Infrastructure.Persistence.Configurations;

internal sealed class ClassBatchConfiguration : IEntityTypeConfiguration<ClassBatch>
{
    public void Configure(EntityTypeBuilder<ClassBatch> b)
    {
        b.ToTable("ClassBatch", "classes");
        b.HasKey(e => e.BatchId);
        b.Property(e => e.BatchId).ValueGeneratedNever();
        b.Property(e => e.BatchId).HasColumnType("uniqueidentifier");
        b.Property(e => e.ClassId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Capacity).HasColumnType("int");
        b.Property(e => e.PriceAmount).HasColumnType("decimal(18,2)");
        b.Property(e => e.Currency).HasColumnType("char(3)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.EnrollmentOpensAt).HasColumnType("datetime");
        b.Property(e => e.EnrollmentClosesAt).HasColumnType("datetime");
        b.Property(e => e.Timezone).HasColumnType("nvarchar(64)");
        b.Property(e => e.TrialCapacity).HasColumnType("int");
        b.Property(e => e.CreatedAt).HasColumnType("datetime");
        b.Property(e => e.UpdatedAt).HasColumnType("datetime");
        b.HasOne<ClassOffering>().WithMany().HasForeignKey(e => e.ClassId).OnDelete(DeleteBehavior.NoAction);
    }
}
