using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "profiles");

            migrationBuilder.CreateTable(
                name: "IdentityCheck",
                schema: "profiles",
                columns: table => new
                {
                    IdentityCheckId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CheckType = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ProviderRef = table.Column<string>(type: "nvarchar(200)", nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    RequestedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    VerificationMethod = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    FailureReasonCode = table.Column<string>(type: "nvarchar(48)", nullable: true),
                    RestrictedEvidenceRef = table.Column<string>(type: "nvarchar(256)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentityCheck", x => x.IdentityCheckId);
                });

            migrationBuilder.CreateTable(
                name: "StudentProfile",
                schema: "profiles",
                columns: table => new
                {
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Grade = table.Column<short>(type: "smallint", nullable: true),
                    StreamId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    BirthDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpectedExamYear = table.Column<short>(type: "smallint", nullable: true),
                    ProfileStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    RegisteredAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentProfile", x => x.StudentId);
                });

            migrationBuilder.CreateTable(
                name: "TeacherProfile",
                schema: "profiles",
                columns: table => new
                {
                    TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PublicName = table.Column<string>(type: "nvarchar(150)", nullable: true),
                    Bio = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ApprovalStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    Headline = table.Column<string>(type: "nvarchar(200)", nullable: true),
                    TeachingExperienceYears = table.Column<short>(type: "smallint", nullable: true),
                    PublicProfilePhotoRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherProfile", x => x.TeacherId);
                });

            migrationBuilder.CreateTable(
                name: "GuardianContact",
                schema: "profiles",
                columns: table => new
                {
                    GuardianId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ContactMethod = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ContactValueEncrypted = table.Column<string>(type: "nvarchar(512)", nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    RelationshipCode = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    FullNameEncrypted = table.Column<string>(type: "nvarchar(512)", nullable: true),
                    ConsentContactStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuardianContact", x => x.GuardianId);
                    table.ForeignKey(
                        name: "FK_GuardianContact_StudentProfile_StudentId",
                        column: x => x.StudentId,
                        principalSchema: "profiles",
                        principalTable: "StudentProfile",
                        principalColumn: "StudentId");
                });

            migrationBuilder.CreateTable(
                name: "StudentSubject",
                schema: "profiles",
                columns: table => new
                {
                    StudentSubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AcademicYear = table.Column<short>(type: "smallint", nullable: true),
                    SelectedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentSubject", x => x.StudentSubjectId);
                    table.ForeignKey(
                        name: "FK_StudentSubject_StudentProfile_StudentId",
                        column: x => x.StudentId,
                        principalSchema: "profiles",
                        principalTable: "StudentProfile",
                        principalColumn: "StudentId");
                });

            migrationBuilder.CreateTable(
                name: "TeacherSubject",
                schema: "profiles",
                columns: table => new
                {
                    TeacherSubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    ApprovalStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    QualificationEvidenceRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherSubject", x => x.TeacherSubjectId);
                    table.ForeignKey(
                        name: "FK_TeacherSubject_TeacherProfile_TeacherId",
                        column: x => x.TeacherId,
                        principalSchema: "profiles",
                        principalTable: "TeacherProfile",
                        principalColumn: "TeacherId");
                });

            migrationBuilder.CreateTable(
                name: "TeacherVerification",
                schema: "profiles",
                columns: table => new
                {
                    VerificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    EvidenceRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    EvidenceType = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    DecisionReasonRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherVerification", x => x.VerificationId);
                    table.ForeignKey(
                        name: "FK_TeacherVerification_TeacherProfile_TeacherId",
                        column: x => x.TeacherId,
                        principalSchema: "profiles",
                        principalTable: "TeacherProfile",
                        principalColumn: "TeacherId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_GuardianContact_StudentId",
                schema: "profiles",
                table: "GuardianContact",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentProfile_UserId",
                schema: "profiles",
                table: "StudentProfile",
                column: "UserId",
                unique: true,
                filter: "[UserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StudentSubject_StudentId",
                schema: "profiles",
                table: "StudentSubject",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherProfile_UserId",
                schema: "profiles",
                table: "TeacherProfile",
                column: "UserId",
                unique: true,
                filter: "[UserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherSubject_TeacherId_SubjectId_MediumCode",
                schema: "profiles",
                table: "TeacherSubject",
                columns: new[] { "TeacherId", "SubjectId", "MediumCode" },
                unique: true,
                filter: "[TeacherId] IS NOT NULL AND [SubjectId] IS NOT NULL AND [MediumCode] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherVerification_TeacherId",
                schema: "profiles",
                table: "TeacherVerification",
                column: "TeacherId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GuardianContact",
                schema: "profiles");

            migrationBuilder.DropTable(
                name: "IdentityCheck",
                schema: "profiles");

            migrationBuilder.DropTable(
                name: "StudentSubject",
                schema: "profiles");

            migrationBuilder.DropTable(
                name: "TeacherSubject",
                schema: "profiles");

            migrationBuilder.DropTable(
                name: "TeacherVerification",
                schema: "profiles");

            migrationBuilder.DropTable(
                name: "StudentProfile",
                schema: "profiles");

            migrationBuilder.DropTable(
                name: "TeacherProfile",
                schema: "profiles");
        }
    }
}
