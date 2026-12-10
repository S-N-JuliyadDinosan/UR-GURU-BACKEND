using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using URGuru.Modules.Community.Domain;

namespace URGuru.Modules.Community.Infrastructure;

public sealed class CommunityEntityConfigurations :
    IEntityTypeConfiguration<ForumPost>,
    IEntityTypeConfiguration<ForumComment>,
    IEntityTypeConfiguration<ForumReport>
{
    public void Configure(EntityTypeBuilder<ForumPost> builder)
    {
        builder.ToTable("ForumPosts", "community");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Title)
            .HasMaxLength(300)
            .IsRequired();

        builder.Property(p => p.Content)
            .HasMaxLength(10000)
            .IsRequired();

        builder.Property(p => p.Status)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.HasMany(p => p.Comments)
            .WithOne(c => c.ForumPost)
            .HasForeignKey(c => c.ForumPostId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.SubjectId, p.Status, p.CreatedAtUtc });
        builder.HasIndex(p => p.AuthorUserId);
    }

    public void Configure(EntityTypeBuilder<ForumComment> builder)
    {
        builder.ToTable("ForumComments", "community");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Content)
            .HasMaxLength(5000)
            .IsRequired();

        builder.Property(c => c.Status)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.HasMany(c => c.Replies)
            .WithOne(r => r.ParentComment)
            .HasForeignKey(r => r.ParentCommentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => new { c.ForumPostId, c.Status });
        builder.HasIndex(c => c.AuthorUserId);
    }

    public void Configure(EntityTypeBuilder<ForumReport> builder)
    {
        builder.ToTable("ForumReports", "community");
        builder.HasKey(r => r.Id);

        builder.HasOne(r => r.ForumPost)
            .WithMany()
            .HasForeignKey(r => r.ForumPostId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(r => r.ForumComment)
            .WithMany()
            .HasForeignKey(r => r.ForumCommentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(r => r.Reason)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(r => r.Status)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        // Exactly one of ForumPostId or ForumCommentId must be set
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_ForumReports_Target",
            "([ForumPostId] IS NOT NULL AND [ForumCommentId] IS NULL) OR ([ForumPostId] IS NULL AND [ForumCommentId] IS NOT NULL)"));

        builder.HasIndex(r => new { r.ForumPostId, r.Status });
        builder.HasIndex(r => new { r.ForumCommentId, r.Status });
        builder.HasIndex(r => r.ReportedByUserId);

        builder.HasIndex(r => new { r.ReportedByUserId, r.ForumPostId })
            .IsUnique()
            .HasFilter("[ForumPostId] IS NOT NULL");

        builder.HasIndex(r => new { r.ReportedByUserId, r.ForumCommentId })
            .IsUnique()
            .HasFilter("[ForumCommentId] IS NOT NULL");
    }
}
