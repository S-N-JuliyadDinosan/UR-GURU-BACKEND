using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M021_AdminOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAtUtc",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClosureReason",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InformationRequest",
                schema: "commerce",
                table: "Refunds",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FlagReason",
                schema: "commerce",
                table: "Payments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FlaggedAtUtc",
                schema: "commerce",
                table: "Payments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReconciledAtUtc",
                schema: "commerce",
                table: "Payments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReconciledByAdminId",
                schema: "commerce",
                table: "Payments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FlagReason",
                schema: "live",
                table: "LiveSessions",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FlaggedAtUtc",
                schema: "live",
                table: "LiveSessions",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SuspendedAtUtc",
                schema: "profiles",
                table: "GuardianContacts",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuspensionReason",
                schema: "profiles",
                table: "GuardianContacts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HoldReason",
                schema: "classes",
                table: "Enrollments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OnHoldAtUtc",
                schema: "classes",
                table: "Enrollments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChangesRequested",
                schema: "classes",
                table: "ClassOfferings",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ChangesRequestedAtUtc",
                schema: "classes",
                table: "ClassOfferings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Announcements",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Audience = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RecipientCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Announcements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlatformSettings",
                schema: "notifications",
                columns: table => new
                {
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Value = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformSettings", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "TrialBookings",
                schema: "classes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LiveSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrialBookings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrialBookings_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalSchema: "classes",
                        principalTable: "ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TutorMessages",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SenderUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromAdmin = table.Column<bool>(type: "bit", nullable: false),
                    Body = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReadAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TutorMessages", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Announcements_Status_PublishedAtUtc",
                schema: "notifications",
                table: "Announcements",
                columns: new[] { "Status", "PublishedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_TrialBookings_BatchId",
                schema: "classes",
                table: "TrialBookings",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_TrialBookings_LiveSessionId_StudentId",
                schema: "classes",
                table: "TrialBookings",
                columns: new[] { "LiveSessionId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_TrialBookings_StudentId_Status",
                schema: "classes",
                table: "TrialBookings",
                columns: new[] { "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_TutorMessages_TeacherProfileId_CreatedAtUtc",
                schema: "notifications",
                table: "TutorMessages",
                columns: new[] { "TeacherProfileId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Announcements",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "PlatformSettings",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "TrialBookings",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "TutorMessages",
                schema: "notifications");

            migrationBuilder.DropColumn(
                name: "ClosedAtUtc",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "ClosureReason",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "InformationRequest",
                schema: "commerce",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "FlagReason",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "FlaggedAtUtc",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ReconciledAtUtc",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ReconciledByAdminId",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "FlagReason",
                schema: "live",
                table: "LiveSessions");

            migrationBuilder.DropColumn(
                name: "FlaggedAtUtc",
                schema: "live",
                table: "LiveSessions");

            migrationBuilder.DropColumn(
                name: "SuspendedAtUtc",
                schema: "profiles",
                table: "GuardianContacts");

            migrationBuilder.DropColumn(
                name: "SuspensionReason",
                schema: "profiles",
                table: "GuardianContacts");

            migrationBuilder.DropColumn(
                name: "HoldReason",
                schema: "classes",
                table: "Enrollments");

            migrationBuilder.DropColumn(
                name: "OnHoldAtUtc",
                schema: "classes",
                table: "Enrollments");

            migrationBuilder.DropColumn(
                name: "ChangesRequested",
                schema: "classes",
                table: "ClassOfferings");

            migrationBuilder.DropColumn(
                name: "ChangesRequestedAtUtc",
                schema: "classes",
                table: "ClassOfferings");
        }
    }
}
