using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.LearningResources.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialLearningResources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "learningresources");

            migrationBuilder.CreateTable(
                name: "LearningResource",
                schema: "learningresources",
                columns: table => new
                {
                    ResourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OwnerTeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", nullable: true),
                    Visibility = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(500)", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LearningResource", x => x.ResourceId);
                });

            migrationBuilder.CreateTable(
                name: "ResourceVersion",
                schema: "learningresources",
                columns: table => new
                {
                    ResourceVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ResourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediaAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VersionNo = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    OriginalFilename = table.Column<string>(type: "nvarchar(255)", nullable: true),
                    ChecksumSha256 = table.Column<string>(type: "char(64)", nullable: true),
                    UploadedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ArchivedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResourceVersion", x => x.ResourceVersionId);
                    table.ForeignKey(
                        name: "FK_ResourceVersion_LearningResource_ResourceId",
                        column: x => x.ResourceId,
                        principalSchema: "learningresources",
                        principalTable: "LearningResource",
                        principalColumn: "ResourceId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ResourceVersion_ResourceId",
                schema: "learningresources",
                table: "ResourceVersion",
                column: "ResourceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ResourceVersion",
                schema: "learningresources");

            migrationBuilder.DropTable(
                name: "LearningResource",
                schema: "learningresources");
        }
    }
}
