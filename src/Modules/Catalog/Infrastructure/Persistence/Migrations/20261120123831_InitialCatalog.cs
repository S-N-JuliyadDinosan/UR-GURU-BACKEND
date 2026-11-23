using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.CreateTable(
                name: "CatalogTranslation",
                schema: "catalog",
                columns: table => new
                {
                    CatalogTranslationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntityType = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    EntityId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    DisplayName = table.Column<string>(type: "nvarchar(200)", nullable: true),
                    VersionNo = table.Column<int>(type: "int", nullable: true),
                    ApprovalStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogTranslation", x => x.CatalogTranslationId);
                });

            migrationBuilder.CreateTable(
                name: "Stream",
                schema: "catalog",
                columns: table => new
                {
                    StreamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(120)", nullable: true),
                    LaunchEnabled = table.Column<bool>(type: "bit", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stream", x => x.StreamId);
                });

            migrationBuilder.CreateTable(
                name: "Subject",
                schema: "catalog",
                columns: table => new
                {
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(120)", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Subject", x => x.SubjectId);
                });

            migrationBuilder.CreateTable(
                name: "StreamSubject",
                schema: "catalog",
                columns: table => new
                {
                    StreamSubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StreamId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsMandatory = table.Column<bool>(type: "bit", nullable: true),
                    LaunchEnabled = table.Column<bool>(type: "bit", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StreamSubject", x => x.StreamSubjectId);
                    table.ForeignKey(
                        name: "FK_StreamSubject_Stream_StreamId",
                        column: x => x.StreamId,
                        principalSchema: "catalog",
                        principalTable: "Stream",
                        principalColumn: "StreamId");
                    table.ForeignKey(
                        name: "FK_StreamSubject_Subject_SubjectId",
                        column: x => x.SubjectId,
                        principalSchema: "catalog",
                        principalTable: "Subject",
                        principalColumn: "SubjectId");
                });

            migrationBuilder.CreateTable(
                name: "SyllabusVersion",
                schema: "catalog",
                columns: table => new
                {
                    SyllabusId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VersionCode = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    EffectiveYear = table.Column<int>(type: "int", nullable: true),
                    ApprovalStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    EffectiveUntilYear = table.Column<int>(type: "int", nullable: true),
                    IsCurrent = table.Column<bool>(type: "bit", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyllabusVersion", x => x.SyllabusId);
                    table.ForeignKey(
                        name: "FK_SyllabusVersion_Subject_SubjectId",
                        column: x => x.SubjectId,
                        principalSchema: "catalog",
                        principalTable: "Subject",
                        principalColumn: "SubjectId");
                });

            migrationBuilder.CreateTable(
                name: "Topic",
                schema: "catalog",
                columns: table => new
                {
                    TopicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SyllabusId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ParentTopicId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Code = table.Column<string>(type: "nvarchar(60)", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(180)", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Topic", x => x.TopicId);
                    table.ForeignKey(
                        name: "FK_Topic_SyllabusVersion_SyllabusId",
                        column: x => x.SyllabusId,
                        principalSchema: "catalog",
                        principalTable: "SyllabusVersion",
                        principalColumn: "SyllabusId");
                    table.ForeignKey(
                        name: "FK_Topic_Topic_ParentTopicId",
                        column: x => x.ParentTopicId,
                        principalSchema: "catalog",
                        principalTable: "Topic",
                        principalColumn: "TopicId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Stream_Code",
                schema: "catalog",
                table: "Stream",
                column: "Code",
                unique: true,
                filter: "[Code] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StreamSubject_StreamId_SubjectId",
                schema: "catalog",
                table: "StreamSubject",
                columns: new[] { "StreamId", "SubjectId" },
                unique: true,
                filter: "[StreamId] IS NOT NULL AND [SubjectId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StreamSubject_SubjectId",
                schema: "catalog",
                table: "StreamSubject",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Subject_Code",
                schema: "catalog",
                table: "Subject",
                column: "Code",
                unique: true,
                filter: "[Code] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SyllabusVersion_SubjectId",
                schema: "catalog",
                table: "SyllabusVersion",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Topic_ParentTopicId",
                schema: "catalog",
                table: "Topic",
                column: "ParentTopicId");

            migrationBuilder.CreateIndex(
                name: "IX_Topic_SyllabusId",
                schema: "catalog",
                table: "Topic",
                column: "SyllabusId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CatalogTranslation",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "StreamSubject",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "Topic",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "Stream",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "SyllabusVersion",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "Subject",
                schema: "catalog");
        }
    }
}
