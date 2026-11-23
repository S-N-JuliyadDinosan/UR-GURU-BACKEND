using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Safeguarding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSafeguarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "safeguarding");

            migrationBuilder.CreateTable(
                name: "ConsentRecord",
                schema: "safeguarding",
                columns: table => new
                {
                    ConsentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    GuardianId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PolicyVersion = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    PurposeCode = table.Column<string>(type: "nvarchar(48)", nullable: true),
                    EvidenceRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    GrantedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    LegalBasisCode = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    ConsentStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CapturedByMethod = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    VerifiedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsentRecord", x => x.ConsentId);
                });

            migrationBuilder.CreateTable(
                name: "SafetyReport",
                schema: "safeguarding",
                columns: table => new
                {
                    ReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReporterUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubjectUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Category = table.Column<string>(type: "nvarchar(48)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    RestrictedEvidenceRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    AssignedToUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RestrictedDescriptionRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    PriorityCode = table.Column<string>(type: "nvarchar(16)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ResolvedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    OutcomeCode = table.Column<string>(type: "nvarchar(40)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SafetyReport", x => x.ReportId);
                });

            migrationBuilder.CreateTable(
                name: "SafetyCaseEvent",
                schema: "safeguarding",
                columns: table => new
                {
                    CaseEventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActionCode = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    OccurredAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    RestrictedNoteRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    PreviousStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    NewStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ActionReasonCode = table.Column<string>(type: "nvarchar(48)", nullable: true),
                    RestrictedEvidenceRef = table.Column<string>(type: "nvarchar(256)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SafetyCaseEvent", x => x.CaseEventId);
                    table.ForeignKey(
                        name: "FK_SafetyCaseEvent_SafetyReport_ReportId",
                        column: x => x.ReportId,
                        principalSchema: "safeguarding",
                        principalTable: "SafetyReport",
                        principalColumn: "ReportId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_SafetyCaseEvent_ReportId",
                schema: "safeguarding",
                table: "SafetyCaseEvent",
                column: "ReportId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsentRecord",
                schema: "safeguarding");

            migrationBuilder.DropTable(
                name: "SafetyCaseEvent",
                schema: "safeguarding");

            migrationBuilder.DropTable(
                name: "SafetyReport",
                schema: "safeguarding");
        }
    }
}
