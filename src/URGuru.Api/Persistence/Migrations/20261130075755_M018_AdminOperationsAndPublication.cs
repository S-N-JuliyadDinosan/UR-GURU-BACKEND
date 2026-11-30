using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M018_AdminOperationsAndPublication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPublished",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PublishedAtUtc",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                schema: "payouts",
                table: "TeacherPayouts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                schema: "payouts",
                table: "TeacherPayouts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "payouts",
                table: "TeacherPayouts",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualRefundedAmount",
                schema: "commerce",
                table: "Refunds",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CompletedAtUtc",
                schema: "commerce",
                table: "Refunds",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompletedByAdminId",
                schema: "commerce",
                table: "Refunds",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CurrencyCode",
                schema: "commerce",
                table: "Refunds",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewReason",
                schema: "commerce",
                table: "Refunds",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "commerce",
                table: "Refunds",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TeacherPayouts_IdempotencyKey",
                schema: "payouts",
                table: "TeacherPayouts",
                column: "IdempotencyKey",
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_ExternalReference",
                schema: "commerce",
                table: "Refunds",
                column: "ExternalReference",
                unique: true,
                filter: "[ExternalReference] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TeacherPayouts_IdempotencyKey",
                schema: "payouts",
                table: "TeacherPayouts");

            migrationBuilder.DropIndex(
                name: "IX_Refunds_ExternalReference",
                schema: "commerce",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "IsPublished",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "PublishedAtUtc",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                schema: "payouts",
                table: "TeacherPayouts");

            migrationBuilder.DropColumn(
                name: "Reason",
                schema: "payouts",
                table: "TeacherPayouts");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "payouts",
                table: "TeacherPayouts");

            migrationBuilder.DropColumn(
                name: "ActualRefundedAmount",
                schema: "commerce",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "CompletedAtUtc",
                schema: "commerce",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "CompletedByAdminId",
                schema: "commerce",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "CurrencyCode",
                schema: "commerce",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ReviewReason",
                schema: "commerce",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "commerce",
                table: "Refunds");
        }
    }
}
