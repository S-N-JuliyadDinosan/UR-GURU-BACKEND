using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M011_DemoUploads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing demos receive RightsDeclared=false. Previously published demos stay
            // hidden from public queries until their rights are reviewed and explicitly recorded.
            migrationBuilder.AddColumn<bool>(
                name: "RightsDeclared",
                schema: "media",
                table: "DemoVideos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "RightsEvidence",
                schema: "media",
                table: "DemoVideos",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UploadExpiresAtUtc",
                schema: "media",
                table: "DemoVideos",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UploadedAtUtc",
                schema: "media",
                table: "DemoVideos",
                type: "datetimeoffset",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RightsDeclared",
                schema: "media",
                table: "DemoVideos");

            migrationBuilder.DropColumn(
                name: "RightsEvidence",
                schema: "media",
                table: "DemoVideos");

            migrationBuilder.DropColumn(
                name: "UploadExpiresAtUtc",
                schema: "media",
                table: "DemoVideos");

            migrationBuilder.DropColumn(
                name: "UploadedAtUtc",
                schema: "media",
                table: "DemoVideos");
        }
    }
}
