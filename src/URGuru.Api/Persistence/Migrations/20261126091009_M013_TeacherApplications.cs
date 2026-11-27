using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M013_TeacherApplications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApplicationStage",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Incomplete");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApplicationSubmittedAtUtc",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CurrentOccupation",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "ExperienceMonths",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeachingMedium",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "TeacherApplicationSubjects",
                schema: "profiles",
                columns: table => new
                {
                    TeacherProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherApplicationSubjects", x => new { x.TeacherProfileId, x.SubjectId });
                    table.ForeignKey(
                        name: "FK_TeacherApplicationSubjects_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalSchema: "catalog",
                        principalTable: "Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeacherApplicationSubjects_TeacherProfiles_TeacherProfileId",
                        column: x => x.TeacherProfileId,
                        principalSchema: "profiles",
                        principalTable: "TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TeacherApplicationSubjects_SubjectId",
                schema: "profiles",
                table: "TeacherApplicationSubjects",
                column: "SubjectId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TeacherApplicationSubjects",
                schema: "profiles");

            migrationBuilder.DropColumn(
                name: "ApplicationStage",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "ApplicationSubmittedAtUtc",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "CurrentOccupation",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "ExperienceMonths",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "TeachingMedium",
                schema: "profiles",
                table: "TeacherProfiles");
        }
    }
}
