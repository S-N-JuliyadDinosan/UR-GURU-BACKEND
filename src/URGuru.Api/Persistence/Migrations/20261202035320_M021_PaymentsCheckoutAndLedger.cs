using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M021_PaymentsCheckoutAndLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TeacherEarnings_OrderId",
                schema: "payouts",
                table: "TeacherEarnings");

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                schema: "commerce",
                table: "Payments",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LastProviderStatusCode",
                schema: "commerce",
                table: "Payments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProviderMethod",
                schema: "commerce",
                table: "Payments",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "commerce",
                table: "Payments",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusMessage",
                schema: "commerce",
                table: "Payments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAtUtc",
                schema: "commerce",
                table: "Payments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiagnosticMessage",
                schema: "commerce",
                table: "PaymentEvents",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OrderId",
                schema: "commerce",
                table: "PaymentEvents",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProviderStatusCode",
                schema: "commerce",
                table: "PaymentEvents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "AccessEndsOnSnapshot",
                schema: "commerce",
                table: "Orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "AccessStartsOnSnapshot",
                schema: "commerce",
                table: "Orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BatchNameSnapshot",
                schema: "commerce",
                table: "Orders",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClassTitleSnapshot",
                schema: "commerce",
                table: "Orders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClientRequestId",
                schema: "commerce",
                table: "Orders",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PaidAtUtc",
                schema: "commerce",
                table: "Orders",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformFeeAmount",
                schema: "commerce",
                table: "Orders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ReconciliationReason",
                schema: "commerce",
                table: "Orders",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundTermsSnapshot",
                schema: "commerce",
                table: "Orders",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "commerce",
                table: "Orders",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SubtotalAmount",
                schema: "commerce",
                table: "Orders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxAmount",
                schema: "commerce",
                table: "Orders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "TotalSessionsSnapshot",
                schema: "commerce",
                table: "Orders",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "payouts",
                table: "FinancialLedgerEntries",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RelatedOrderId",
                schema: "payouts",
                table: "FinancialLedgerEntries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RelatedTransactionGroupId",
                schema: "payouts",
                table: "FinancialLedgerEntries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TeacherEarnings_OrderId",
                schema: "payouts",
                table: "TeacherEarnings",
                column: "OrderId",
                unique: true,
                filter: "[OrderId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_OrderId_IdempotencyKey",
                schema: "commerce",
                table: "Payments",
                columns: new[] { "OrderId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentEvents_OrderId",
                schema: "commerce",
                table: "PaymentEvents",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_StudentId_ClientRequestId",
                schema: "commerce",
                table: "Orders",
                columns: new[] { "StudentId", "ClientRequestId" },
                unique: true,
                filter: "[ClientRequestId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_PlatformFee",
                schema: "commerce",
                table: "Orders",
                sql: "[PlatformFeeAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_Subtotal",
                schema: "commerce",
                table: "Orders",
                sql: "[SubtotalAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_Tax",
                schema: "commerce",
                table: "Orders",
                sql: "[TaxAmount] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialLedgerEntries_AccountCode",
                schema: "payouts",
                table: "FinancialLedgerEntries",
                column: "AccountCode");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialLedgerEntries_CreatedAtUtc",
                schema: "payouts",
                table: "FinancialLedgerEntries",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialLedgerEntries_RelatedOrderId",
                schema: "payouts",
                table: "FinancialLedgerEntries",
                column: "RelatedOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialLedgerEntries_RelatedTransactionGroupId",
                schema: "payouts",
                table: "FinancialLedgerEntries",
                column: "RelatedTransactionGroupId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TeacherEarnings_OrderId",
                schema: "payouts",
                table: "TeacherEarnings");

            migrationBuilder.DropIndex(
                name: "IX_Payments_OrderId_IdempotencyKey",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_PaymentEvents_OrderId",
                schema: "commerce",
                table: "PaymentEvents");

            migrationBuilder.DropIndex(
                name: "IX_Orders_StudentId_ClientRequestId",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_PlatformFee",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_Subtotal",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_Tax",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_FinancialLedgerEntries_AccountCode",
                schema: "payouts",
                table: "FinancialLedgerEntries");

            migrationBuilder.DropIndex(
                name: "IX_FinancialLedgerEntries_CreatedAtUtc",
                schema: "payouts",
                table: "FinancialLedgerEntries");

            migrationBuilder.DropIndex(
                name: "IX_FinancialLedgerEntries_RelatedOrderId",
                schema: "payouts",
                table: "FinancialLedgerEntries");

            migrationBuilder.DropIndex(
                name: "IX_FinancialLedgerEntries_RelatedTransactionGroupId",
                schema: "payouts",
                table: "FinancialLedgerEntries");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "LastProviderStatusCode",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ProviderMethod",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "StatusMessage",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                schema: "commerce",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "DiagnosticMessage",
                schema: "commerce",
                table: "PaymentEvents");

            migrationBuilder.DropColumn(
                name: "OrderId",
                schema: "commerce",
                table: "PaymentEvents");

            migrationBuilder.DropColumn(
                name: "ProviderStatusCode",
                schema: "commerce",
                table: "PaymentEvents");

            migrationBuilder.DropColumn(
                name: "AccessEndsOnSnapshot",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "AccessStartsOnSnapshot",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "BatchNameSnapshot",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ClassTitleSnapshot",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ClientRequestId",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaidAtUtc",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PlatformFeeAmount",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReconciliationReason",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RefundTermsSnapshot",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "SubtotalAmount",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "TaxAmount",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "TotalSessionsSnapshot",
                schema: "commerce",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "payouts",
                table: "FinancialLedgerEntries");

            migrationBuilder.DropColumn(
                name: "RelatedOrderId",
                schema: "payouts",
                table: "FinancialLedgerEntries");

            migrationBuilder.DropColumn(
                name: "RelatedTransactionGroupId",
                schema: "payouts",
                table: "FinancialLedgerEntries");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherEarnings_OrderId",
                schema: "payouts",
                table: "TeacherEarnings",
                column: "OrderId");
        }
    }
}
