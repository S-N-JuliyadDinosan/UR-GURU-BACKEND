using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M017_ForumReportDuplicateIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ForumReports_ReportedByUserId_ForumCommentId",
                schema: "community",
                table: "ForumReports",
                columns: new[] { "ReportedByUserId", "ForumCommentId" },
                unique: true,
                filter: "[ForumCommentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ForumReports_ReportedByUserId_ForumPostId",
                schema: "community",
                table: "ForumReports",
                columns: new[] { "ReportedByUserId", "ForumPostId" },
                unique: true,
                filter: "[ForumPostId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ForumReports_ReportedByUserId_ForumCommentId",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropIndex(
                name: "IX_ForumReports_ReportedByUserId_ForumPostId",
                schema: "community",
                table: "ForumReports");
        }
    }
}
