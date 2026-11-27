using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M014_TeacherPrecheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ApplicationVersion",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "InformationRequest",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TeacherApplicationReviews",
                schema: "profiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewedByAdminId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Decision = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherApplicationReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeacherApplicationReviews_TeacherProfiles_TeacherProfileId",
                        column: x => x.TeacherProfileId,
                        principalSchema: "profiles",
                        principalTable: "TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeacherApplicationReviews_Users_ReviewedByAdminId",
                        column: x => x.ReviewedByAdminId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TeacherApplicationReviews_ReviewedByAdminId",
                schema: "profiles",
                table: "TeacherApplicationReviews",
                column: "ReviewedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherApplicationReviews_TeacherProfileId_ReviewedAtUtc",
                schema: "profiles",
                table: "TeacherApplicationReviews",
                columns: new[] { "TeacherProfileId", "ReviewedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TeacherApplicationReviews",
                schema: "profiles");

            migrationBuilder.DropColumn(
                name: "ApplicationVersion",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "InformationRequest",
                schema: "profiles",
                table: "TeacherProfiles");
        }
    }
}
