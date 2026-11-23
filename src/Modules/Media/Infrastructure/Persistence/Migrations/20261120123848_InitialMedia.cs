using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Media.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialMedia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "media");

            migrationBuilder.CreateTable(
                name: "MediaAsset",
                schema: "media",
                columns: table => new
                {
                    MediaAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StorageKey = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    ContentType = table.Column<string>(type: "nvarchar(80)", nullable: true),
                    ProcessingStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    Visibility = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ByteSize = table.Column<long>(type: "bigint", nullable: true),
                    ChecksumSha256 = table.Column<string>(type: "char(64)", nullable: true),
                    OriginalFilename = table.Column<string>(type: "nvarchar(255)", nullable: true),
                    DurationSeconds = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    TranscodeJobRef = table.Column<string>(type: "nvarchar(160)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MediaAsset", x => x.MediaAssetId);
                });

            migrationBuilder.CreateTable(
                name: "ExplanationVideo",
                schema: "media",
                columns: table => new
                {
                    ExplanationVideoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TranslationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediaAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmittedByTeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    ReviewStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    SpokenLanguageCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    SubtitleAssetRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    RightsStatus = table.Column<string>(type: "nvarchar(24)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExplanationVideo", x => x.ExplanationVideoId);
                    table.ForeignKey(
                        name: "FK_ExplanationVideo_MediaAsset_MediaAssetId",
                        column: x => x.MediaAssetId,
                        principalSchema: "media",
                        principalTable: "MediaAsset",
                        principalColumn: "MediaAssetId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExplanationVideo_MediaAssetId",
                schema: "media",
                table: "ExplanationVideo",
                column: "MediaAssetId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExplanationVideo",
                schema: "media");

            migrationBuilder.DropTable(
                name: "MediaAsset",
                schema: "media");
        }
    }
}
