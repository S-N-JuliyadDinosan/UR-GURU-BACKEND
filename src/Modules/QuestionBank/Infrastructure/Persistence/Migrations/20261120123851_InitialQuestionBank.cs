using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialQuestionBank : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "questionbank");

            migrationBuilder.CreateTable(
                name: "PaperSource",
                schema: "questionbank",
                columns: table => new
                {
                    PaperSourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExamYear = table.Column<int>(type: "int", nullable: true),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    RightsStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    Attribution = table.Column<string>(type: "nvarchar(250)", nullable: true),
                    PaperCode = table.Column<string>(type: "nvarchar(48)", nullable: true),
                    PaperType = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    SourceDocumentRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    RightsEvidenceRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    RightsVerifiedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ImportBatchRef = table.Column<string>(type: "nvarchar(160)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaperSource", x => x.PaperSourceId);
                });

            migrationBuilder.CreateTable(
                name: "QuestionConcept",
                schema: "questionbank",
                columns: table => new
                {
                    QuestionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaperSourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SyllabusId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TopicId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Difficulty = table.Column<string>(type: "nvarchar(16)", nullable: true),
                    ApprovalStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    SourceQuestionNumber = table.Column<string>(type: "nvarchar(16)", nullable: true),
                    Marks = table.Column<decimal>(type: "decimal(8,2)", nullable: true),
                    TagCodesJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuestionConcept", x => x.QuestionId);
                    table.ForeignKey(
                        name: "FK_QuestionConcept_PaperSource_PaperSourceId",
                        column: x => x.PaperSourceId,
                        principalSchema: "questionbank",
                        principalTable: "PaperSource",
                        principalColumn: "PaperSourceId");
                });

            migrationBuilder.CreateTable(
                name: "CanonicalOption",
                schema: "questionbank",
                columns: table => new
                {
                    CanonicalOptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuestionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OptionKey = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CanonicalOption", x => x.CanonicalOptionId);
                    table.ForeignKey(
                        name: "FK_CanonicalOption_QuestionConcept_QuestionId",
                        column: x => x.QuestionId,
                        principalSchema: "questionbank",
                        principalTable: "QuestionConcept",
                        principalColumn: "QuestionId");
                });

            migrationBuilder.CreateTable(
                name: "QuestionTranslation",
                schema: "questionbank",
                columns: table => new
                {
                    TranslationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuestionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    VersionNo = table.Column<int>(type: "int", nullable: true),
                    ContentRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ApprovedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ContentChecksum = table.Column<string>(type: "char(64)", nullable: true),
                    ReviewerCommentRef = table.Column<string>(type: "nvarchar(256)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuestionTranslation", x => x.TranslationId);
                    table.ForeignKey(
                        name: "FK_QuestionTranslation_QuestionConcept_QuestionId",
                        column: x => x.QuestionId,
                        principalSchema: "questionbank",
                        principalTable: "QuestionConcept",
                        principalColumn: "QuestionId");
                });

            migrationBuilder.CreateTable(
                name: "AnswerKeyVersion",
                schema: "questionbank",
                columns: table => new
                {
                    AnswerKeyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuestionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CorrectCanonicalOptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VersionNo = table.Column<int>(type: "int", nullable: true),
                    ApprovedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    JustificationRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    IsCurrent = table.Column<bool>(type: "bit", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnswerKeyVersion", x => x.AnswerKeyId);
                    table.ForeignKey(
                        name: "FK_AnswerKeyVersion_CanonicalOption_CorrectCanonicalOptionId",
                        column: x => x.CorrectCanonicalOptionId,
                        principalSchema: "questionbank",
                        principalTable: "CanonicalOption",
                        principalColumn: "CanonicalOptionId");
                    table.ForeignKey(
                        name: "FK_AnswerKeyVersion_QuestionConcept_QuestionId",
                        column: x => x.QuestionId,
                        principalSchema: "questionbank",
                        principalTable: "QuestionConcept",
                        principalColumn: "QuestionId");
                });

            migrationBuilder.CreateTable(
                name: "ContentReviewEvent",
                schema: "questionbank",
                columns: table => new
                {
                    ReviewEventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TranslationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VideoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Decision = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    PreviousStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    NewStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ReviewNotesRef = table.Column<string>(type: "nvarchar(256)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentReviewEvent", x => x.ReviewEventId);
                    table.ForeignKey(
                        name: "FK_ContentReviewEvent_QuestionTranslation_TranslationId",
                        column: x => x.TranslationId,
                        principalSchema: "questionbank",
                        principalTable: "QuestionTranslation",
                        principalColumn: "TranslationId");
                });

            migrationBuilder.CreateTable(
                name: "QuestionMedia",
                schema: "questionbank",
                columns: table => new
                {
                    QuestionMediaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TranslationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediaAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DisplayOrder = table.Column<short>(type: "smallint", nullable: true),
                    AltTextRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    CaptionRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    MediaRole = table.Column<string>(type: "nvarchar(32)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuestionMedia", x => x.QuestionMediaId);
                    table.ForeignKey(
                        name: "FK_QuestionMedia_QuestionTranslation_TranslationId",
                        column: x => x.TranslationId,
                        principalSchema: "questionbank",
                        principalTable: "QuestionTranslation",
                        principalColumn: "TranslationId");
                });

            migrationBuilder.CreateTable(
                name: "TranslatedOption",
                schema: "questionbank",
                columns: table => new
                {
                    TranslatedOptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TranslationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CanonicalOptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DisplayOrder = table.Column<short>(type: "smallint", nullable: true),
                    TextRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    ContentFormat = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    MathMarkupRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TranslatedOption", x => x.TranslatedOptionId);
                    table.ForeignKey(
                        name: "FK_TranslatedOption_CanonicalOption_CanonicalOptionId",
                        column: x => x.CanonicalOptionId,
                        principalSchema: "questionbank",
                        principalTable: "CanonicalOption",
                        principalColumn: "CanonicalOptionId");
                    table.ForeignKey(
                        name: "FK_TranslatedOption_QuestionTranslation_TranslationId",
                        column: x => x.TranslationId,
                        principalSchema: "questionbank",
                        principalTable: "QuestionTranslation",
                        principalColumn: "TranslationId");
                });

            migrationBuilder.CreateTable(
                name: "ExplanationText",
                schema: "questionbank",
                columns: table => new
                {
                    ExplanationTextId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TranslationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AnswerKeyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VersionNo = table.Column<int>(type: "int", nullable: true),
                    BodyRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    RichTextFormat = table.Column<string>(type: "nvarchar(24)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExplanationText", x => x.ExplanationTextId);
                    table.ForeignKey(
                        name: "FK_ExplanationText_AnswerKeyVersion_AnswerKeyId",
                        column: x => x.AnswerKeyId,
                        principalSchema: "questionbank",
                        principalTable: "AnswerKeyVersion",
                        principalColumn: "AnswerKeyId");
                    table.ForeignKey(
                        name: "FK_ExplanationText_QuestionTranslation_TranslationId",
                        column: x => x.TranslationId,
                        principalSchema: "questionbank",
                        principalTable: "QuestionTranslation",
                        principalColumn: "TranslationId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AnswerKeyVersion_CorrectCanonicalOptionId",
                schema: "questionbank",
                table: "AnswerKeyVersion",
                column: "CorrectCanonicalOptionId");

            migrationBuilder.CreateIndex(
                name: "IX_AnswerKeyVersion_QuestionId_VersionNo",
                schema: "questionbank",
                table: "AnswerKeyVersion",
                columns: new[] { "QuestionId", "VersionNo" },
                unique: true,
                filter: "[QuestionId] IS NOT NULL AND [VersionNo] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CanonicalOption_QuestionId_OptionKey",
                schema: "questionbank",
                table: "CanonicalOption",
                columns: new[] { "QuestionId", "OptionKey" },
                unique: true,
                filter: "[QuestionId] IS NOT NULL AND [OptionKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ContentReviewEvent_TranslationId",
                schema: "questionbank",
                table: "ContentReviewEvent",
                column: "TranslationId");

            migrationBuilder.CreateIndex(
                name: "IX_ExplanationText_AnswerKeyId",
                schema: "questionbank",
                table: "ExplanationText",
                column: "AnswerKeyId");

            migrationBuilder.CreateIndex(
                name: "IX_ExplanationText_TranslationId",
                schema: "questionbank",
                table: "ExplanationText",
                column: "TranslationId");

            migrationBuilder.CreateIndex(
                name: "IX_QuestionConcept_PaperSourceId",
                schema: "questionbank",
                table: "QuestionConcept",
                column: "PaperSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_QuestionMedia_TranslationId",
                schema: "questionbank",
                table: "QuestionMedia",
                column: "TranslationId");

            migrationBuilder.CreateIndex(
                name: "IX_QuestionTranslation_QuestionId_MediumCode_VersionNo",
                schema: "questionbank",
                table: "QuestionTranslation",
                columns: new[] { "QuestionId", "MediumCode", "VersionNo" },
                unique: true,
                filter: "[QuestionId] IS NOT NULL AND [MediumCode] IS NOT NULL AND [VersionNo] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TranslatedOption_CanonicalOptionId",
                schema: "questionbank",
                table: "TranslatedOption",
                column: "CanonicalOptionId");

            migrationBuilder.CreateIndex(
                name: "IX_TranslatedOption_TranslationId_CanonicalOptionId",
                schema: "questionbank",
                table: "TranslatedOption",
                columns: new[] { "TranslationId", "CanonicalOptionId" },
                unique: true,
                filter: "[TranslationId] IS NOT NULL AND [CanonicalOptionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TranslatedOption_TranslationId_DisplayOrder",
                schema: "questionbank",
                table: "TranslatedOption",
                columns: new[] { "TranslationId", "DisplayOrder" },
                unique: true,
                filter: "[TranslationId] IS NOT NULL AND [DisplayOrder] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContentReviewEvent",
                schema: "questionbank");

            migrationBuilder.DropTable(
                name: "ExplanationText",
                schema: "questionbank");

            migrationBuilder.DropTable(
                name: "QuestionMedia",
                schema: "questionbank");

            migrationBuilder.DropTable(
                name: "TranslatedOption",
                schema: "questionbank");

            migrationBuilder.DropTable(
                name: "AnswerKeyVersion",
                schema: "questionbank");

            migrationBuilder.DropTable(
                name: "QuestionTranslation",
                schema: "questionbank");

            migrationBuilder.DropTable(
                name: "CanonicalOption",
                schema: "questionbank");

            migrationBuilder.DropTable(
                name: "QuestionConcept",
                schema: "questionbank");

            migrationBuilder.DropTable(
                name: "PaperSource",
                schema: "questionbank");
        }
    }
}
