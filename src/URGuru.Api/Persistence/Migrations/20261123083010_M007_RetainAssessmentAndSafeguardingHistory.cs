using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M007_RetainAssessmentAndSafeguardingHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ForumComments_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumComments");

            migrationBuilder.DropForeignKey(
                name: "FK_ForumReports_ForumComments_ForumCommentId",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropForeignKey(
                name: "FK_ForumReports_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropForeignKey(
                name: "FK_SupportCaseActions_SupportCases_SupportCaseId",
                schema: "safeguarding",
                table: "SupportCaseActions");

            migrationBuilder.DropForeignKey(
                name: "FK_XactAssignmentStudents_XactAssignments_AssignmentId",
                schema: "xact",
                table: "XactAssignmentStudents");

            migrationBuilder.DropForeignKey(
                name: "FK_XactAttemptAnswers_XactAttempts_AttemptId",
                schema: "xact",
                table: "XactAttemptAnswers");

            migrationBuilder.DropForeignKey(
                name: "FK_XactExamQuestions_XactExams_ExamId",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.AddForeignKey(
                name: "FK_ForumComments_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumComments",
                column: "ForumPostId",
                principalSchema: "community",
                principalTable: "ForumPosts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ForumReports_ForumComments_ForumCommentId",
                schema: "community",
                table: "ForumReports",
                column: "ForumCommentId",
                principalSchema: "community",
                principalTable: "ForumComments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ForumReports_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumReports",
                column: "ForumPostId",
                principalSchema: "community",
                principalTable: "ForumPosts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SupportCaseActions_SupportCases_SupportCaseId",
                schema: "safeguarding",
                table: "SupportCaseActions",
                column: "SupportCaseId",
                principalSchema: "safeguarding",
                principalTable: "SupportCases",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_XactAssignmentStudents_XactAssignments_AssignmentId",
                schema: "xact",
                table: "XactAssignmentStudents",
                column: "AssignmentId",
                principalSchema: "xact",
                principalTable: "XactAssignments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_XactAttemptAnswers_XactAttempts_AttemptId",
                schema: "xact",
                table: "XactAttemptAnswers",
                column: "AttemptId",
                principalSchema: "xact",
                principalTable: "XactAttempts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_XactExamQuestions_XactExams_ExamId",
                schema: "xact",
                table: "XactExamQuestions",
                column: "ExamId",
                principalSchema: "xact",
                principalTable: "XactExams",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ForumComments_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumComments");

            migrationBuilder.DropForeignKey(
                name: "FK_ForumReports_ForumComments_ForumCommentId",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropForeignKey(
                name: "FK_ForumReports_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumReports");

            migrationBuilder.DropForeignKey(
                name: "FK_SupportCaseActions_SupportCases_SupportCaseId",
                schema: "safeguarding",
                table: "SupportCaseActions");

            migrationBuilder.DropForeignKey(
                name: "FK_XactAssignmentStudents_XactAssignments_AssignmentId",
                schema: "xact",
                table: "XactAssignmentStudents");

            migrationBuilder.DropForeignKey(
                name: "FK_XactAttemptAnswers_XactAttempts_AttemptId",
                schema: "xact",
                table: "XactAttemptAnswers");

            migrationBuilder.DropForeignKey(
                name: "FK_XactExamQuestions_XactExams_ExamId",
                schema: "xact",
                table: "XactExamQuestions");

            migrationBuilder.AddForeignKey(
                name: "FK_ForumComments_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumComments",
                column: "ForumPostId",
                principalSchema: "community",
                principalTable: "ForumPosts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ForumReports_ForumComments_ForumCommentId",
                schema: "community",
                table: "ForumReports",
                column: "ForumCommentId",
                principalSchema: "community",
                principalTable: "ForumComments",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ForumReports_ForumPosts_ForumPostId",
                schema: "community",
                table: "ForumReports",
                column: "ForumPostId",
                principalSchema: "community",
                principalTable: "ForumPosts",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_SupportCaseActions_SupportCases_SupportCaseId",
                schema: "safeguarding",
                table: "SupportCaseActions",
                column: "SupportCaseId",
                principalSchema: "safeguarding",
                principalTable: "SupportCases",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_XactAssignmentStudents_XactAssignments_AssignmentId",
                schema: "xact",
                table: "XactAssignmentStudents",
                column: "AssignmentId",
                principalSchema: "xact",
                principalTable: "XactAssignments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_XactAttemptAnswers_XactAttempts_AttemptId",
                schema: "xact",
                table: "XactAttemptAnswers",
                column: "AttemptId",
                principalSchema: "xact",
                principalTable: "XactAttempts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_XactExamQuestions_XactExams_ExamId",
                schema: "xact",
                table: "XactExamQuestions",
                column: "ExamId",
                principalSchema: "xact",
                principalTable: "XactExams",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
