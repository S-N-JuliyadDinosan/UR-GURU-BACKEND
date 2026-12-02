using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M020_XactExamsAndContentVersioning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowDifficultyFilter",
                schema: "xact",
                table: "XactExams",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ClientRequestId",
                schema: "xact",
                table: "XactExams",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GracePeriodSeconds",
                schema: "xact",
                table: "XactExams",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsTimed",
                schema: "xact",
                table: "XactExams",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "MarksPerCorrect",
                schema: "xact",
                table: "XactExams",
                type: "decimal(6,2)",
                precision: 6,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MaxScore",
                schema: "xact",
                table: "XactExams",
                type: "decimal(8,2)",
                precision: 8,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "NegativeMarksPerIncorrect",
                schema: "xact",
                table: "XactExams",
                type: "decimal(6,2)",
                precision: 6,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerStudentId",
                schema: "xact",
                table: "XactExams",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestedDifficulty",
                schema: "xact",
                table: "XactExams",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RevealPolicy",
                schema: "xact",
                table: "XactExams",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ScoringPolicyVersion",
                schema: "xact",
                table: "XactExams",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SourcePaperId",
                schema: "xact",
                table: "XactExams",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourcePaperYear",
                schema: "xact",
                table: "XactExams",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AnswerKeyVersion",
                schema: "xact",
                table: "XactExamQuestions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "AnswerKeyVersionId",
                schema: "xact",
                table: "XactExamQuestions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CorrectOptionIdSnapshot",
                schema: "xact",
                table: "XactExamQuestions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Difficulty",
                schema: "xact",
                table: "XactExamQuestions",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OptionsJsonSnapshot",
                schema: "xact",
                table: "XactExamQuestions",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SourceAttribution",
                schema: "xact",
                table: "XactExamQuestions",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "SourcePaperYear",
                schema: "xact",
                table: "XactExamQuestions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StemSnapshot",
                schema: "xact",
                table: "XactExamQuestions",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TopicId",
                schema: "xact",
                table: "XactExamQuestions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TopicName",
                schema: "xact",
                table: "XactExamQuestions",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TranslationId",
                schema: "xact",
                table: "XactExamQuestions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "TranslationVersion",
                schema: "xact",
                table: "XactExamQuestions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "WrittenExplanationSnapshot",
                schema: "xact",
                table: "XactExamQuestions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Score",
                schema: "xact",
                table: "XactAttempts",
                type: "decimal(8,2)",
                precision: 8,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(5,2)",
                oldPrecision: 5,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MaxScore",
                schema: "xact",
                table: "XactAttempts",
                type: "decimal(8,2)",
                precision: 8,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PolicyVersionSnapshot",
                schema: "xact",
                table: "XactAttempts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "xact",
                table: "XactAttempts",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<string>(
                name: "ScoringSummaryJson",
                schema: "xact",
                table: "XactAttempts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SelectedOption",
                schema: "xact",
                table: "XactAttemptAnswers",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50,
                oldNullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LastClientSequence",
                schema: "xact",
                table: "XactAttemptAnswers",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "LastIdempotencyKey",
                schema: "xact",
                table: "XactAttemptAnswers",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "XactPastPapers",
                schema: "xact",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExternalQuestionSourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaperCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    Medium = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ExpectedQuestionCount = table.Column<int>(type: "int", nullable: false),
                    RightsStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    RightsReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Attribution = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_XactPastPapers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_XactPastPapers_ExternalQuestionSources_ExternalQuestionSourceId",
                        column: x => x.ExternalQuestionSourceId,
                        principalSchema: "xact",
                        principalTable: "ExternalQuestionSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_XactPastPapers_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalSchema: "catalog",
                        principalTable: "Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "XactQuestionConcepts",
                schema: "xact",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExternalQuestionSourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PastPaperId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CanonicalQuestionKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TopicId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    TopicName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SourcePaperYear = table.Column<int>(type: "int", nullable: true),
                    Difficulty = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    RightsStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Attribution = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_XactQuestionConcepts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_XactQuestionConcepts_ExternalQuestionSources_ExternalQuestionSourceId",
                        column: x => x.ExternalQuestionSourceId,
                        principalSchema: "xact",
                        principalTable: "ExternalQuestionSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_XactQuestionConcepts_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalSchema: "catalog",
                        principalTable: "Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_XactQuestionConcepts_XactPastPapers_PastPaperId",
                        column: x => x.PastPaperId,
                        principalSchema: "xact",
                        principalTable: "XactPastPapers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "XactQuestionTranslations",
                schema: "xact",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuestionConceptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TranslationKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    Medium = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Stem = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OptionsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ApprovalStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ApprovedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_XactQuestionTranslations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_XactQuestionTranslations_XactQuestionConcepts_QuestionConceptId",
                        column: x => x.QuestionConceptId,
                        principalSchema: "xact",
                        principalTable: "XactQuestionConcepts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "XactAnswerKeyVersions",
                schema: "xact",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuestionTranslationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AnswerKeyCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    CorrectOptionId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    WrittenExplanation = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ExplanationVideoReference = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ApprovalStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ApprovedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_XactAnswerKeyVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_XactAnswerKeyVersions_XactQuestionTranslations_QuestionTranslationId",
                        column: x => x.QuestionTranslationId,
                        principalSchema: "xact",
                        principalTable: "XactQuestionTranslations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_XactExams_OwnerStudentId_ClientRequestId",
                schema: "xact",
                table: "XactExams",
                columns: new[] { "OwnerStudentId", "ClientRequestId" },
                unique: true,
                filter: "[OwnerStudentId] IS NOT NULL AND [ClientRequestId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_XactExamQuestions_ExamId_ExternalQuestionId",
                schema: "xact",
                table: "XactExamQuestions",
                columns: new[] { "ExamId", "ExternalQuestionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_XactAnswerKeyVersions_QuestionTranslationId_ApprovalStatus_IsActive",
                schema: "xact",
                table: "XactAnswerKeyVersions",
                columns: new[] { "QuestionTranslationId", "ApprovalStatus", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_XactAnswerKeyVersions_QuestionTranslationId_VersionNumber",
                schema: "xact",
                table: "XactAnswerKeyVersions",
                columns: new[] { "QuestionTranslationId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_XactPastPapers_ExternalQuestionSourceId_PaperCode",
                schema: "xact",
                table: "XactPastPapers",
                columns: new[] { "ExternalQuestionSourceId", "PaperCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_XactPastPapers_SubjectId_Year_Medium_RightsStatus",
                schema: "xact",
                table: "XactPastPapers",
                columns: new[] { "SubjectId", "Year", "Medium", "RightsStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_XactQuestionConcepts_ExternalQuestionSourceId_CanonicalQuestionKey",
                schema: "xact",
                table: "XactQuestionConcepts",
                columns: new[] { "ExternalQuestionSourceId", "CanonicalQuestionKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_XactQuestionConcepts_PastPaperId",
                schema: "xact",
                table: "XactQuestionConcepts",
                column: "PastPaperId");

            migrationBuilder.CreateIndex(
                name: "IX_XactQuestionConcepts_SubjectId_TopicId_RightsStatus_IsActive",
                schema: "xact",
                table: "XactQuestionConcepts",
                columns: new[] { "SubjectId", "TopicId", "RightsStatus", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_XactQuestionTranslations_Medium_ApprovalStatus_IsActive",
                schema: "xact",
                table: "XactQuestionTranslations",
                columns: new[] { "Medium", "ApprovalStatus", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_XactQuestionTranslations_QuestionConceptId_Medium_VersionNumber",
                schema: "xact",
                table: "XactQuestionTranslations",
                columns: new[] { "QuestionConceptId", "Medium", "VersionNumber" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_XactExams_StudentProfiles_OwnerStudentId",
                schema: "xact",
                table: "XactExams",
                column: "OwnerStudentId",
                principalSchema: "profiles",
                principalTable: "StudentProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_XactExams_StudentProfiles_OwnerStudentId",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropTable(
                name: "XactAnswerKeyVersions",
                schema: "xact");

            migrationBuilder.DropTable(
                name: "XactQuestionTranslations",
                schema: "xact");

            migrationBuilder.DropTable(
                name: "XactQuestionConcepts",
                schema: "xact");

            migrationBuilder.DropTable(
                name: "XactPastPapers",
                schema: "xact");

            migrationBuilder.DropIndex(
                name: "IX_XactExams_OwnerStudentId_ClientRequestId",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropIndex(
                name: "IX_XactExamQuestions_ExamId_ExternalQuestionId",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "AllowDifficultyFilter",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "ClientRequestId",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "GracePeriodSeconds",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "IsTimed",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "MarksPerCorrect",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "MaxScore",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "NegativeMarksPerIncorrect",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "OwnerStudentId",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "RequestedDifficulty",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "RevealPolicy",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "ScoringPolicyVersion",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "SourcePaperId",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "SourcePaperYear",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "AnswerKeyVersion",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "AnswerKeyVersionId",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "CorrectOptionIdSnapshot",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "Difficulty",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "OptionsJsonSnapshot",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "SourceAttribution",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "SourcePaperYear",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "StemSnapshot",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "TopicId",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "TopicName",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "TranslationId",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "TranslationVersion",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "WrittenExplanationSnapshot",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.DropColumn(
                name: "MaxScore",
                schema: "xact",
                table: "XactAttempts");

            migrationBuilder.DropColumn(
                name: "PolicyVersionSnapshot",
                schema: "xact",
                table: "XactAttempts");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "xact",
                table: "XactAttempts");

            migrationBuilder.DropColumn(
                name: "ScoringSummaryJson",
                schema: "xact",
                table: "XactAttempts");

            migrationBuilder.DropColumn(
                name: "LastClientSequence",
                schema: "xact",
                table: "XactAttemptAnswers");

            migrationBuilder.DropColumn(
                name: "LastIdempotencyKey",
                schema: "xact",
                table: "XactAttemptAnswers");

            migrationBuilder.AlterColumn<decimal>(
                name: "Score",
                schema: "xact",
                table: "XactAttempts",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(8,2)",
                oldPrecision: 8,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SelectedOption",
                schema: "xact",
                table: "XactAttemptAnswers",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100,
                oldNullable: true);
        }
    }
}
