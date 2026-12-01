using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M017_LiveClassesAndAttendance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LiveSessions_ProviderSessionId",
                schema: "live",
                table: "LiveSessions");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "live",
                table: "LiveSessions",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClosedReason",
                schema: "live",
                table: "LiveAttendances",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsReconciled",
                schema: "live",
                table: "LiveAttendances",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ProviderJoinEventId",
                schema: "live",
                table: "LiveAttendances",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProviderLeaveEventId",
                schema: "live",
                table: "LiveAttendances",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LiveSessionChangeLogs",
                schema: "live",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LiveSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChangeType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PreviousStartAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    PreviousEndAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    NewStartAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    NewEndAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiveSessionChangeLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LiveSessionChangeLogs_LiveSessions_LiveSessionId",
                        column: x => x.LiveSessionId,
                        principalSchema: "live",
                        principalTable: "LiveSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LiveSessionParticipantStates",
                schema: "live",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LiveSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CanScreenShare = table.Column<bool>(type: "bit", nullable: false),
                    IsRemoved = table.Column<bool>(type: "bit", nullable: false),
                    RemovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RemovedReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiveSessionParticipantStates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LiveSessionParticipantStates_LiveSessions_LiveSessionId",
                        column: x => x.LiveSessionId,
                        principalSchema: "live",
                        principalTable: "LiveSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LiveSessionParticipantStates_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LiveWebhookEvents",
                schema: "live",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProviderEventId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    RoomName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ParticipantIdentity = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    LiveSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Outcome = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ReceivedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EventCreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiveWebhookEvents", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LiveSessions_ProviderSessionId",
                schema: "live",
                table: "LiveSessions",
                column: "ProviderSessionId",
                unique: true,
                filter: "[ProviderSessionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LiveAttendances_ProviderJoinEventId",
                schema: "live",
                table: "LiveAttendances",
                column: "ProviderJoinEventId");

            migrationBuilder.CreateIndex(
                name: "IX_LiveSessionChangeLogs_LiveSessionId_CreatedAtUtc",
                schema: "live",
                table: "LiveSessionChangeLogs",
                columns: new[] { "LiveSessionId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_LiveSessionParticipantStates_LiveSessionId_UserId",
                schema: "live",
                table: "LiveSessionParticipantStates",
                columns: new[] { "LiveSessionId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LiveSessionParticipantStates_UserId",
                schema: "live",
                table: "LiveSessionParticipantStates",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_LiveWebhookEvents_ProviderEventId",
                schema: "live",
                table: "LiveWebhookEvents",
                column: "ProviderEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LiveWebhookEvents_ReceivedAtUtc",
                schema: "live",
                table: "LiveWebhookEvents",
                column: "ReceivedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LiveSessionChangeLogs",
                schema: "live");

            migrationBuilder.DropTable(
                name: "LiveSessionParticipantStates",
                schema: "live");

            migrationBuilder.DropTable(
                name: "LiveWebhookEvents",
                schema: "live");

            migrationBuilder.DropIndex(
                name: "IX_LiveSessions_ProviderSessionId",
                schema: "live",
                table: "LiveSessions");

            migrationBuilder.DropIndex(
                name: "IX_LiveAttendances_ProviderJoinEventId",
                schema: "live",
                table: "LiveAttendances");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "live",
                table: "LiveSessions");

            migrationBuilder.DropColumn(
                name: "ClosedReason",
                schema: "live",
                table: "LiveAttendances");

            migrationBuilder.DropColumn(
                name: "IsReconciled",
                schema: "live",
                table: "LiveAttendances");

            migrationBuilder.DropColumn(
                name: "ProviderJoinEventId",
                schema: "live",
                table: "LiveAttendances");

            migrationBuilder.DropColumn(
                name: "ProviderLeaveEventId",
                schema: "live",
                table: "LiveAttendances");

            migrationBuilder.CreateIndex(
                name: "IX_LiveSessions_ProviderSessionId",
                schema: "live",
                table: "LiveSessions",
                column: "ProviderSessionId");
        }
    }
}
