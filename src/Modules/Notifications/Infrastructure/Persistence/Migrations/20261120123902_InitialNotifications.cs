using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "notifications");

            migrationBuilder.CreateTable(
                name: "Notification",
                schema: "notifications",
                columns: table => new
                {
                    NotificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EventCode = table.Column<string>(type: "nvarchar(48)", nullable: true),
                    PayloadRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    TemplateCode = table.Column<string>(type: "nvarchar(64)", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    ReadAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notification", x => x.NotificationId);
                });

            migrationBuilder.CreateTable(
                name: "OutboxMessage",
                schema: "notifications",
                columns: table => new
                {
                    OutboxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwningModule = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    EventType = table.Column<string>(type: "nvarchar(60)", nullable: true),
                    AggregateId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PayloadRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    ProcessedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    OccurredAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    RetryCount = table.Column<int>(type: "int", nullable: true),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(100)", nullable: true),
                    LastErrorRef = table.Column<string>(type: "nvarchar(256)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMessage", x => x.OutboxId);
                });

            migrationBuilder.CreateTable(
                name: "NotificationDelivery",
                schema: "notifications",
                columns: table => new
                {
                    DeliveryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NotificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Channel = table.Column<string>(type: "nvarchar(16)", nullable: true),
                    ProviderRef = table.Column<string>(type: "nvarchar(120)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: true),
                    NextRetryAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    LastAttemptAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    DeliveredAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    FailureCode = table.Column<string>(type: "nvarchar(48)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationDelivery", x => x.DeliveryId);
                    table.ForeignKey(
                        name: "FK_NotificationDelivery_Notification_NotificationId",
                        column: x => x.NotificationId,
                        principalSchema: "notifications",
                        principalTable: "Notification",
                        principalColumn: "NotificationId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDelivery_NotificationId",
                schema: "notifications",
                table: "NotificationDelivery",
                column: "NotificationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NotificationDelivery",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "OutboxMessage",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "Notification",
                schema: "notifications");
        }
    }
}
