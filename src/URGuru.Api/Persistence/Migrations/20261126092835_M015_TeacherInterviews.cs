using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M015_TeacherInterviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TeacherInterviews",
                schema: "profiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ScheduledByHrId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ScheduledAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    MeetLink = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Result = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ResultByHrId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ResultAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    NotificationStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherInterviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeacherInterviews_TeacherProfiles_TeacherProfileId",
                        column: x => x.TeacherProfileId,
                        principalSchema: "profiles",
                        principalTable: "TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeacherInterviews_Users_ResultByHrId",
                        column: x => x.ResultByHrId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeacherInterviews_Users_ScheduledByHrId",
                        column: x => x.ScheduledByHrId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "Roles",
                columns: new[] { "Id", "ConcurrencyStamp", "Description", "Name", "NormalizedName" },
                values: new object[] { new Guid("99999999-9999-9999-9999-999999999999"), "f02f2e3f-4367-4166-8824-7000b786859e", "Teacher interview staff", "HR", "HR" });

            migrationBuilder.CreateIndex(
                name: "IX_TeacherInterviews_ResultByHrId",
                schema: "profiles",
                table: "TeacherInterviews",
                column: "ResultByHrId");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherInterviews_ScheduledByHrId",
                schema: "profiles",
                table: "TeacherInterviews",
                column: "ScheduledByHrId");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherInterviews_TeacherProfileId_CreatedAtUtc",
                schema: "profiles",
                table: "TeacherInterviews",
                columns: new[] { "TeacherProfileId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TeacherInterviews",
                schema: "profiles");

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "Roles",
                keyColumn: "Id",
                keyValue: new Guid("99999999-9999-9999-9999-999999999999"));
        }
    }
}
