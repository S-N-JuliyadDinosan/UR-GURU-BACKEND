using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.AuditReporting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProtectedAuditReasons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AuditReason",
                schema: "auditreporting",
                columns: table => new
                {
                    AuditId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProtectedText = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditReason", x => x.AuditId);
                    table.ForeignKey(
                        name: "FK_AuditReason_AuditEvent_AuditId",
                        column: x => x.AuditId,
                        principalSchema: "auditreporting",
                        principalTable: "AuditEvent",
                        principalColumn: "AuditId");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditReason",
                schema: "auditreporting");
        }
    }
}
