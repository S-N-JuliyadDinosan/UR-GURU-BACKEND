using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.AuditReporting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialAuditReporting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "auditreporting");

            migrationBuilder.CreateTable(
                name: "AuditEvent",
                schema: "auditreporting",
                columns: table => new
                {
                    AuditId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Action = table.Column<string>(type: "nvarchar(64)", nullable: true),
                    EntityType = table.Column<string>(type: "nvarchar(64)", nullable: true),
                    EntityId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OccurredAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    RestrictedMetaRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(100)", nullable: true),
                    IpAddressHash = table.Column<string>(type: "char(64)", nullable: true),
                    EventHash = table.Column<string>(type: "char(64)", nullable: true),
                    OutcomeCode = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    SourceModule = table.Column<string>(type: "nvarchar(40)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditEvent", x => x.AuditId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditEvent",
                schema: "auditreporting");
        }
    }
}
