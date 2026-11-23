using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.LiveSessions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialLiveSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "livesessions");

            migrationBuilder.CreateTable(
                name: "LiveSession",
                schema: "livesessions",
                columns: table => new
                {
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StartsAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    EndsAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ProviderRef = table.Column<string>(type: "nvarchar(200)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", nullable: true),
                    ProviderCode = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    JoinOpensAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    JoinClosesAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CancellationReasonCode = table.Column<string>(type: "nvarchar(48)", nullable: true),
                    RecordingPolicyCode = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiveSession", x => x.SessionId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LiveSession",
                schema: "livesessions");
        }
    }
}
