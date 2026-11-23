using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M004_LiveSessionsAndXact : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "xact");

            migrationBuilder.EnsureSchema(
                name: "live");

            migrationBuilder.CreateTable(
                name: "ExternalQuestionSources",
                schema: "xact",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProviderCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    PermissionStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    PermissionReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PermissionReviewedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AllowedCachingPolicy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalQuestionSources", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LiveSessions",
                schema: "live",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ScheduledStartAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ScheduledEndAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ProviderName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, defaultValue: "LiveKit"),
                    ProviderSessionId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ActualStartAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ActualEndAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CancellationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiveSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LiveSessions_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalSchema: "classes",
                        principalTable: "ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "XactExams",
                schema: "xact",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExamType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Medium = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    OwnerTeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    QuestionCount = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_XactExams", x => x.Id);
                    table.CheckConstraint("CK_XactExams_Duration", "[DurationMinutes] > 0");
                    table.CheckConstraint("CK_XactExams_Questions", "[QuestionCount] >= 0");
                    table.ForeignKey(
                        name: "FK_XactExams_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalSchema: "catalog",
                        principalTable: "Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_XactExams_TeacherProfiles_OwnerTeacherId",
                        column: x => x.OwnerTeacherId,
                        principalSchema: "profiles",
                        principalTable: "TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LiveAttendances",
                schema: "live",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LiveSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    JoinedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LeftAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ProviderParticipantId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    DurationSeconds = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiveAttendances", x => x.Id);
                    table.CheckConstraint("CK_LiveAttendance_Duration", "[DurationSeconds] >= 0");
                    table.ForeignKey(
                        name: "FK_LiveAttendances_LiveSessions_LiveSessionId",
                        column: x => x.LiveSessionId,
                        principalSchema: "live",
                        principalTable: "LiveSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LiveAttendances_StudentProfiles_StudentId",
                        column: x => x.StudentId,
                        principalSchema: "profiles",
                        principalTable: "StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "XactAttempts",
                schema: "xact",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DeadlineAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Score = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    CorrectCount = table.Column<int>(type: "int", nullable: false),
                    IncorrectCount = table.Column<int>(type: "int", nullable: false),
                    UnansweredCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_XactAttempts", x => x.Id);
                    table.CheckConstraint("CK_XactAttempts_Counts", "[CorrectCount] >= 0 AND [IncorrectCount] >= 0 AND [UnansweredCount] >= 0");
                    table.ForeignKey(
                        name: "FK_XactAttempts_StudentProfiles_StudentId",
                        column: x => x.StudentId,
                        principalSchema: "profiles",
                        principalTable: "StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_XactAttempts_XactExams_ExamId",
                        column: x => x.ExamId,
                        principalSchema: "xact",
                        principalTable: "XactExams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "XactExamQuestions",
                schema: "xact",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExternalQuestionSourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExternalQuestionId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    PermittedSnapshotReference = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_XactExamQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_XactExamQuestions_ExternalQuestionSources_ExternalQuestionSourceId",
                        column: x => x.ExternalQuestionSourceId,
                        principalSchema: "xact",
                        principalTable: "ExternalQuestionSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_XactExamQuestions_XactExams_ExamId",
                        column: x => x.ExamId,
                        principalSchema: "xact",
                        principalTable: "XactExams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "XactAttemptAnswers",
                schema: "xact",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExamQuestionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SelectedOption = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    SavedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IsCorrect = table.Column<bool>(type: "bit", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_XactAttemptAnswers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_XactAttemptAnswers_XactAttempts_AttemptId",
                        column: x => x.AttemptId,
                        principalSchema: "xact",
                        principalTable: "XactAttempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_XactAttemptAnswers_XactExamQuestions_ExamQuestionId",
                        column: x => x.ExamQuestionId,
                        principalSchema: "xact",
                        principalTable: "XactExamQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalQuestionSources_ProviderCode",
                schema: "xact",
                table: "ExternalQuestionSources",
                column: "ProviderCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LiveAttendances_LiveSessionId_StudentId",
                schema: "live",
                table: "LiveAttendances",
                columns: new[] { "LiveSessionId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_LiveAttendances_StudentId",
                schema: "live",
                table: "LiveAttendances",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_LiveSessions_BatchId_Status_ScheduledStartAtUtc",
                schema: "live",
                table: "LiveSessions",
                columns: new[] { "BatchId", "Status", "ScheduledStartAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_LiveSessions_ProviderSessionId",
                schema: "live",
                table: "LiveSessions",
                column: "ProviderSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_XactAttemptAnswers_AttemptId_ExamQuestionId",
                schema: "xact",
                table: "XactAttemptAnswers",
                columns: new[] { "AttemptId", "ExamQuestionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_XactAttemptAnswers_ExamQuestionId",
                schema: "xact",
                table: "XactAttemptAnswers",
                column: "ExamQuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_XactAttempts_ExamId_StudentId_Status",
                schema: "xact",
                table: "XactAttempts",
                columns: new[] { "ExamId", "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_XactAttempts_StudentId",
                schema: "xact",
                table: "XactAttempts",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_XactExamQuestions_ExamId_ExternalQuestionSourceId_ExternalQuestionId",
                schema: "xact",
                table: "XactExamQuestions",
                columns: new[] { "ExamId", "ExternalQuestionSourceId", "ExternalQuestionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_XactExamQuestions_ExamId_Position",
                schema: "xact",
                table: "XactExamQuestions",
                columns: new[] { "ExamId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_XactExamQuestions_ExternalQuestionSourceId",
                schema: "xact",
                table: "XactExamQuestions",
                column: "ExternalQuestionSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_XactExams_OwnerTeacherId",
                schema: "xact",
                table: "XactExams",
                column: "OwnerTeacherId");

            migrationBuilder.CreateIndex(
                name: "IX_XactExams_SubjectId_Status",
                schema: "xact",
                table: "XactExams",
                columns: new[] { "SubjectId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LiveAttendances",
                schema: "live");

            migrationBuilder.DropTable(
                name: "XactAttemptAnswers",
                schema: "xact");

            migrationBuilder.DropTable(
                name: "LiveSessions",
                schema: "live");

            migrationBuilder.DropTable(
                name: "XactAttempts",
                schema: "xact");

            migrationBuilder.DropTable(
                name: "XactExamQuestions",
                schema: "xact");

            migrationBuilder.DropTable(
                name: "ExternalQuestionSources",
                schema: "xact");

            migrationBuilder.DropTable(
                name: "XactExams",
                schema: "xact");
        }
    }
}
