using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Payouts.Domain.Entities;

namespace URGuru.Modules.Payouts.Infrastructure.Persistence.Configurations;

internal sealed class TeacherEarningConfiguration : IEntityTypeConfiguration<TeacherEarning>
{
    public void Configure(EntityTypeBuilder<TeacherEarning> b)
    {
        b.ToTable("TeacherEarning", "payouts");
        b.HasKey(e => e.EarningId);
        b.Property(e => e.EarningId).ValueGeneratedNever();
        b.Property(e => e.EarningId).HasColumnType("uniqueidentifier");
        b.Property(e => e.EnrollmentId).HasColumnType("uniqueidentifier");
        b.Property(e => e.TeacherId).HasColumnType("uniqueidentifier");
        b.Property(e => e.Gross).HasColumnType("decimal(18,2)");
        b.Property(e => e.Commission).HasColumnType("decimal(18,2)");
        b.Property(e => e.Net).HasColumnType("decimal(18,2)");
        b.Property(e => e.Status).HasColumnType("nvarchar(24)");
        b.Property(e => e.CommissionRate).HasColumnType("decimal(7,4)");
        b.Property(e => e.GatewayFeeShare).HasColumnType("decimal(18,2)");
        b.Property(e => e.Currency).HasColumnType("nvarchar(3)");
        b.Property(e => e.CalculatedAt).HasColumnType("datetime");
        b.Property(e => e.ApprovedAt).HasColumnType("datetime");
    }
}
