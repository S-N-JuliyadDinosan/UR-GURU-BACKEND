using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentLearningPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StudentLearningPreference",
                schema: "profiles",
                columns: table => new
                {
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PreferredMediumCode = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: true),
                    NotificationEnabled = table.Column<bool>(type: "bit", nullable: false),
                    StudyReminderEnabled = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentLearningPreference", x => x.StudentId);
                    table.ForeignKey(
                        name: "FK_StudentLearningPreference_StudentProfile_StudentId",
                        column: x => x.StudentId,
                        principalSchema: "profiles",
                        principalTable: "StudentProfile",
                        principalColumn: "StudentId");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StudentLearningPreference",
                schema: "profiles");
        }
    }
}
