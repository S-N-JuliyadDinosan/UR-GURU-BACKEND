using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Assessment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialAssessment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "assessment");

            migrationBuilder.CreateTable(
                name: "MockPreset",
                schema: "assessment",
                columns: table => new
                {
                    PresetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    QuestionCount = table.Column<int>(type: "int", nullable: true),
                    DurationMinutes = table.Column<int>(type: "int", nullable: true),
                    DifficultyPolicy = table.Column<string>(type: "nvarchar(60)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", nullable: true),
                    RetakeLimit = table.Column<int>(type: "int", nullable: true),
                    MarksPerCorrect = table.Column<decimal>(type: "decimal(8,2)", nullable: true),
                    MarksPerIncorrect = table.Column<decimal>(type: "decimal(8,2)", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MockPreset", x => x.PresetId);
                });

            migrationBuilder.CreateTable(
                name: "TeacherPaper",
                schema: "assessment",
                columns: table => new
                {
                    TeacherPaperId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(220)", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(500)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ArchivedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherPaper", x => x.TeacherPaperId);
                });

            migrationBuilder.CreateTable(
                name: "MockExam",
                schema: "assessment",
                columns: table => new
                {
                    MockExamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PresetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PaperSourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExamMode = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    DifficultyMixJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TimeLimitSeconds = table.Column<int>(type: "int", nullable: true),
                    AttemptLimit = table.Column<int>(type: "int", nullable: true),
                    GeneratedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ScoringPolicyVersion = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    ItemCount = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MockExam", x => x.MockExamId);
                    table.ForeignKey(
                        name: "FK_MockExam_MockPreset_PresetId",
                        column: x => x.PresetId,
                        principalSchema: "assessment",
                        principalTable: "MockPreset",
                        principalColumn: "PresetId");
                });

            migrationBuilder.CreateTable(
                name: "TeacherPaperVersion",
                schema: "assessment",
                columns: table => new
                {
                    PaperVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherPaperId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VersionNo = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    TotalQuestions = table.Column<int>(type: "int", nullable: true),
                    DurationMinutes = table.Column<int>(type: "int", nullable: true),
                    ScoringPolicyVersion = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    PublishedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherPaperVersion", x => x.PaperVersionId);
                    table.ForeignKey(
                        name: "FK_TeacherPaperVersion_TeacherPaper_TeacherPaperId",
                        column: x => x.TeacherPaperId,
                        principalSchema: "assessment",
                        principalTable: "TeacherPaper",
                        principalColumn: "TeacherPaperId");
                });

            migrationBuilder.CreateTable(
                name: "MockExamItem",
                schema: "assessment",
                columns: table => new
                {
                    ExamItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MockExamId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TranslationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AnswerKeyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ItemOrder = table.Column<short>(type: "smallint", nullable: true),
                    Marks = table.Column<decimal>(type: "decimal(8,2)", nullable: true),
                    ContentSnapshotHash = table.Column<string>(type: "char(64)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MockExamItem", x => x.ExamItemId);
                    table.ForeignKey(
                        name: "FK_MockExamItem_MockExam_MockExamId",
                        column: x => x.MockExamId,
                        principalSchema: "assessment",
                        principalTable: "MockExam",
                        principalColumn: "MockExamId");
                });

            migrationBuilder.CreateTable(
                name: "MockExamTopic",
                schema: "assessment",
                columns: table => new
                {
                    MockExamTopicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MockExamId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TopicId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    QuestionWeight = table.Column<decimal>(type: "decimal(5,2)", nullable: true),
                    SelectedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MockExamTopic", x => x.MockExamTopicId);
                    table.ForeignKey(
                        name: "FK_MockExamTopic_MockExam_MockExamId",
                        column: x => x.MockExamId,
                        principalSchema: "assessment",
                        principalTable: "MockExam",
                        principalColumn: "MockExamId");
                });

            migrationBuilder.CreateTable(
                name: "Assignment",
                schema: "assessment",
                columns: table => new
                {
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaperVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OpensAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    DueAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    AttemptLimit = table.Column<int>(type: "int", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", nullable: true),
                    InstructionsRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    TimeLimitMinutes = table.Column<int>(type: "int", nullable: true),
                    AllowLate = table.Column<bool>(type: "bit", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Assignment", x => x.AssignmentId);
                    table.ForeignKey(
                        name: "FK_Assignment_TeacherPaperVersion_PaperVersionId",
                        column: x => x.PaperVersionId,
                        principalSchema: "assessment",
                        principalTable: "TeacherPaperVersion",
                        principalColumn: "PaperVersionId");
                });

            migrationBuilder.CreateTable(
                name: "TeacherPaperItem",
                schema: "assessment",
                columns: table => new
                {
                    TeacherPaperItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaperVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TranslationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AnswerKeyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ItemOrder = table.Column<short>(type: "smallint", nullable: true),
                    Marks = table.Column<decimal>(type: "decimal(8,2)", nullable: true),
                    ContentSnapshotHash = table.Column<string>(type: "char(64)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherPaperItem", x => x.TeacherPaperItemId);
                    table.ForeignKey(
                        name: "FK_TeacherPaperItem_TeacherPaperVersion_PaperVersionId",
                        column: x => x.PaperVersionId,
                        principalSchema: "assessment",
                        principalTable: "TeacherPaperVersion",
                        principalColumn: "PaperVersionId");
                });

            migrationBuilder.CreateTable(
                name: "AssignmentRecipient",
                schema: "assessment",
                columns: table => new
                {
                    AssignmentRecipientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AccessStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    AssignedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    LastNotifiedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    StatusReasonCode = table.Column<string>(type: "nvarchar(48)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssignmentRecipient", x => x.AssignmentRecipientId);
                    table.ForeignKey(
                        name: "FK_AssignmentRecipient_Assignment_AssignmentId",
                        column: x => x.AssignmentId,
                        principalSchema: "assessment",
                        principalTable: "Assignment",
                        principalColumn: "AssignmentId");
                });

            migrationBuilder.CreateTable(
                name: "ExamAttempt",
                schema: "assessment",
                columns: table => new
                {
                    AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MockExamId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AssignmentRecipientId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    LastAutosaveAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    TimeSpentSeconds = table.Column<int>(type: "int", nullable: true),
                    SubmittedReasonCode = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    AttemptNumber = table.Column<int>(type: "int", nullable: true),
                    GradingVersion = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamAttempt", x => x.AttemptId);
                    table.ForeignKey(
                        name: "FK_ExamAttempt_AssignmentRecipient_AssignmentRecipientId",
                        column: x => x.AssignmentRecipientId,
                        principalSchema: "assessment",
                        principalTable: "AssignmentRecipient",
                        principalColumn: "AssignmentRecipientId");
                    table.ForeignKey(
                        name: "FK_ExamAttempt_MockExam_MockExamId",
                        column: x => x.MockExamId,
                        principalSchema: "assessment",
                        principalTable: "MockExam",
                        principalColumn: "MockExamId");
                });

            migrationBuilder.CreateTable(
                name: "AttemptAnswer",
                schema: "assessment",
                columns: table => new
                {
                    AttemptAnswerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExamItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TeacherPaperItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CanonicalOptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SavedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ResponseState = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    SaveSequence = table.Column<int>(type: "int", nullable: true),
                    IsFlagged = table.Column<bool>(type: "bit", nullable: true),
                    OptionSnapshotRef = table.Column<string>(type: "nvarchar(256)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttemptAnswer", x => x.AttemptAnswerId);
                    table.ForeignKey(
                        name: "FK_AttemptAnswer_ExamAttempt_AttemptId",
                        column: x => x.AttemptId,
                        principalSchema: "assessment",
                        principalTable: "ExamAttempt",
                        principalColumn: "AttemptId");
                    table.ForeignKey(
                        name: "FK_AttemptAnswer_MockExamItem_ExamItemId",
                        column: x => x.ExamItemId,
                        principalSchema: "assessment",
                        principalTable: "MockExamItem",
                        principalColumn: "ExamItemId");
                    table.ForeignKey(
                        name: "FK_AttemptAnswer_TeacherPaperItem_TeacherPaperItemId",
                        column: x => x.TeacherPaperItemId,
                        principalSchema: "assessment",
                        principalTable: "TeacherPaperItem",
                        principalColumn: "TeacherPaperItemId");
                });

            migrationBuilder.CreateTable(
                name: "ExamResult",
                schema: "assessment",
                columns: table => new
                {
                    ResultId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ScoringPolicyVersion = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CorrectCount = table.Column<int>(type: "int", nullable: true),
                    IncorrectCount = table.Column<int>(type: "int", nullable: true),
                    UnansweredCount = table.Column<int>(type: "int", nullable: true),
                    Score = table.Column<decimal>(type: "decimal(10,2)", nullable: true),
                    FinalizedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    TotalQuestions = table.Column<int>(type: "int", nullable: true),
                    MaximumScore = table.Column<decimal>(type: "decimal(10,2)", nullable: true),
                    Percentage = table.Column<decimal>(type: "decimal(6,2)", nullable: true),
                    TopicBreakdownRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    RegradedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    IsFinal = table.Column<bool>(type: "bit", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamResult", x => x.ResultId);
                    table.ForeignKey(
                        name: "FK_ExamResult_ExamAttempt_AttemptId",
                        column: x => x.AttemptId,
                        principalSchema: "assessment",
                        principalTable: "ExamAttempt",
                        principalColumn: "AttemptId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Assignment_PaperVersionId",
                schema: "assessment",
                table: "Assignment",
                column: "PaperVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_AssignmentRecipient_AssignmentId_StudentId",
                schema: "assessment",
                table: "AssignmentRecipient",
                columns: new[] { "AssignmentId", "StudentId" },
                unique: true,
                filter: "[AssignmentId] IS NOT NULL AND [StudentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AttemptAnswer_AttemptId",
                schema: "assessment",
                table: "AttemptAnswer",
                column: "AttemptId");

            migrationBuilder.CreateIndex(
                name: "IX_AttemptAnswer_ExamItemId",
                schema: "assessment",
                table: "AttemptAnswer",
                column: "ExamItemId");

            migrationBuilder.CreateIndex(
                name: "IX_AttemptAnswer_TeacherPaperItemId",
                schema: "assessment",
                table: "AttemptAnswer",
                column: "TeacherPaperItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamAttempt_AssignmentRecipientId",
                schema: "assessment",
                table: "ExamAttempt",
                column: "AssignmentRecipientId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamAttempt_MockExamId",
                schema: "assessment",
                table: "ExamAttempt",
                column: "MockExamId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamResult_AttemptId",
                schema: "assessment",
                table: "ExamResult",
                column: "AttemptId",
                unique: true,
                filter: "[AttemptId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MockExam_PresetId",
                schema: "assessment",
                table: "MockExam",
                column: "PresetId");

            migrationBuilder.CreateIndex(
                name: "IX_MockExamItem_MockExamId_ItemOrder",
                schema: "assessment",
                table: "MockExamItem",
                columns: new[] { "MockExamId", "ItemOrder" },
                unique: true,
                filter: "[MockExamId] IS NOT NULL AND [ItemOrder] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MockExamItem_MockExamId_TranslationId",
                schema: "assessment",
                table: "MockExamItem",
                columns: new[] { "MockExamId", "TranslationId" },
                unique: true,
                filter: "[MockExamId] IS NOT NULL AND [TranslationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MockExamTopic_MockExamId_TopicId",
                schema: "assessment",
                table: "MockExamTopic",
                columns: new[] { "MockExamId", "TopicId" },
                unique: true,
                filter: "[MockExamId] IS NOT NULL AND [TopicId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherPaperItem_PaperVersionId",
                schema: "assessment",
                table: "TeacherPaperItem",
                column: "PaperVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherPaperVersion_TeacherPaperId",
                schema: "assessment",
                table: "TeacherPaperVersion",
                column: "TeacherPaperId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttemptAnswer",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "ExamResult",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "MockExamTopic",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "MockExamItem",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "TeacherPaperItem",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "ExamAttempt",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "AssignmentRecipient",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "MockExam",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "Assignment",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "MockPreset",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "TeacherPaperVersion",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "TeacherPaper",
                schema: "assessment");
        }
    }
}
