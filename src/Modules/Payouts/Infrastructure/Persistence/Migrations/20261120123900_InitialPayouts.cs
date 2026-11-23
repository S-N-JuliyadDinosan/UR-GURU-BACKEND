using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Payouts.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialPayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "payouts");

            migrationBuilder.CreateTable(
                name: "PayoutBatch",
                schema: "payouts",
                columns: table => new
                {
                    PayoutBatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", nullable: true),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    ScheduledAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ReleasedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ProviderBatchRef = table.Column<string>(type: "nvarchar(160)", nullable: true),
                    FailureReasonCode = table.Column<string>(type: "nvarchar(48)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayoutBatch", x => x.PayoutBatchId);
                });

            migrationBuilder.CreateTable(
                name: "TeacherEarning",
                schema: "payouts",
                columns: table => new
                {
                    EarningId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Gross = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Commission = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Net = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CommissionRate = table.Column<decimal>(type: "decimal(7,4)", nullable: true),
                    GatewayFeeShare = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", nullable: true),
                    CalculatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherEarning", x => x.EarningId);
                });

            migrationBuilder.CreateTable(
                name: "PayoutItem",
                schema: "payouts",
                columns: table => new
                {
                    PayoutItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PayoutBatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EarningId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    BankReference = table.Column<string>(type: "nvarchar(120)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    PaidAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    FailureCode = table.Column<string>(type: "nvarchar(48)", nullable: true),
                    PayeeSnapshotRef = table.Column<string>(type: "nvarchar(256)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayoutItem", x => x.PayoutItemId);
                    table.ForeignKey(
                        name: "FK_PayoutItem_PayoutBatch_PayoutBatchId",
                        column: x => x.PayoutBatchId,
                        principalSchema: "payouts",
                        principalTable: "PayoutBatch",
                        principalColumn: "PayoutBatchId");
                    table.ForeignKey(
                        name: "FK_PayoutItem_TeacherEarning_EarningId",
                        column: x => x.EarningId,
                        principalSchema: "payouts",
                        principalTable: "TeacherEarning",
                        principalColumn: "EarningId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PayoutItem_EarningId",
                schema: "payouts",
                table: "PayoutItem",
                column: "EarningId");

            migrationBuilder.CreateIndex(
                name: "IX_PayoutItem_PayoutBatchId",
                schema: "payouts",
                table: "PayoutItem",
                column: "PayoutBatchId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PayoutItem",
                schema: "payouts");

            migrationBuilder.DropTable(
                name: "PayoutBatch",
                schema: "payouts");

            migrationBuilder.DropTable(
                name: "TeacherEarning",
                schema: "payouts");
        }
    }
}
