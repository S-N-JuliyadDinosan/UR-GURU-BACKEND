using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M016_TeacherFinalReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TeacherFinalReviews",
                schema: "profiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewedByAdminId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Decision = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    NotificationStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherFinalReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeacherFinalReviews_TeacherProfiles_TeacherProfileId",
                        column: x => x.TeacherProfileId,
                        principalSchema: "profiles",
                        principalTable: "TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeacherFinalReviews_Users_ReviewedByAdminId",
                        column: x => x.ReviewedByAdminId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TeacherFinalReviews_ReviewedByAdminId",
                schema: "profiles",
                table: "TeacherFinalReviews",
                column: "ReviewedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherFinalReviews_TeacherProfileId_ReviewedAtUtc",
                schema: "profiles",
                table: "TeacherFinalReviews",
                columns: new[] { "TeacherProfileId", "ReviewedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TeacherFinalReviews",
                schema: "profiles");
        }
    }
}
