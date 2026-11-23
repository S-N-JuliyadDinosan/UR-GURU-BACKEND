using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Commerce.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCommerce : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "commerce");

            migrationBuilder.CreateTable(
                name: "Offer",
                schema: "commerce",
                columns: table => new
                {
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfferType = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(160)", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Currency = table.Column<string>(type: "char(3)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    StartsAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    EndsAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    TaxInclusive = table.Column<bool>(type: "bit", nullable: true),
                    VersionNo = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Offer", x => x.OfferId);
                });

            migrationBuilder.CreateTable(
                name: "OrderHeader",
                schema: "commerce",
                columns: table => new
                {
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reference = table.Column<string>(type: "nvarchar(80)", nullable: true),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Currency = table.Column<string>(type: "char(3)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    SubtotalAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    TaxAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(120)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    PaidAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CustomerSnapshotRef = table.Column<string>(type: "nvarchar(256)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderHeader", x => x.OrderId);
                });

            migrationBuilder.CreateTable(
                name: "XactPackage",
                schema: "commerce",
                columns: table => new
                {
                    PackageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", nullable: true),
                    AccessDays = table.Column<int>(type: "int", nullable: true),
                    MockAllowance = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(500)", nullable: true),
                    FeatureFlagsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_XactPackage", x => x.PackageId);
                });

            migrationBuilder.CreateTable(
                name: "OfferClassBatch",
                schema: "commerce",
                columns: table => new
                {
                    OfferClassBatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: true),
                    AddedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OfferClassBatch", x => x.OfferClassBatchId);
                    table.ForeignKey(
                        name: "FK_OfferClassBatch_Offer_OfferId",
                        column: x => x.OfferId,
                        principalSchema: "commerce",
                        principalTable: "Offer",
                        principalColumn: "OfferId");
                });

            migrationBuilder.CreateTable(
                name: "OrderItem",
                schema: "commerce",
                columns: table => new
                {
                    OrderItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Currency = table.Column<string>(type: "char(3)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ItemType = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: true),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    TaxAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    RefundedAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    DescriptionSnapshot = table.Column<string>(type: "nvarchar(255)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderItem", x => x.OrderItemId);
                    table.ForeignKey(
                        name: "FK_OrderItem_Offer_OfferId",
                        column: x => x.OfferId,
                        principalSchema: "commerce",
                        principalTable: "Offer",
                        principalColumn: "OfferId");
                    table.ForeignKey(
                        name: "FK_OrderItem_OrderHeader_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "commerce",
                        principalTable: "OrderHeader",
                        principalColumn: "OrderId");
                });

            migrationBuilder.CreateTable(
                name: "PaymentAttempt",
                schema: "commerce",
                columns: table => new
                {
                    PaymentAttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Provider = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    ProviderRef = table.Column<string>(type: "nvarchar(120)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", nullable: true),
                    MethodCode = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    InitiatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    FailureCode = table.Column<string>(type: "nvarchar(48)", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(120)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAttempt", x => x.PaymentAttemptId);
                    table.ForeignKey(
                        name: "FK_PaymentAttempt_OrderHeader_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "commerce",
                        principalTable: "OrderHeader",
                        principalColumn: "OrderId");
                });

            migrationBuilder.CreateTable(
                name: "OfferXactPackage",
                schema: "commerce",
                columns: table => new
                {
                    OfferXactPackageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PackageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: true),
                    AddedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OfferXactPackage", x => x.OfferXactPackageId);
                    table.ForeignKey(
                        name: "FK_OfferXactPackage_Offer_OfferId",
                        column: x => x.OfferId,
                        principalSchema: "commerce",
                        principalTable: "Offer",
                        principalColumn: "OfferId");
                    table.ForeignKey(
                        name: "FK_OfferXactPackage_XactPackage_PackageId",
                        column: x => x.PackageId,
                        principalSchema: "commerce",
                        principalTable: "XactPackage",
                        principalColumn: "PackageId");
                });

            migrationBuilder.CreateTable(
                name: "Entitlement",
                schema: "commerce",
                columns: table => new
                {
                    EntitlementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ScopeType = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ValidFrom = table.Column<DateTime>(type: "datetime", nullable: true),
                    ValidUntil = table.Column<DateTime>(type: "datetime", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ScopeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AccessPolicyVersion = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    GrantedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    RevocationReasonCode = table.Column<string>(type: "nvarchar(48)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Entitlement", x => x.EntitlementId);
                    table.ForeignKey(
                        name: "FK_Entitlement_OrderItem_OrderItemId",
                        column: x => x.OrderItemId,
                        principalSchema: "commerce",
                        principalTable: "OrderItem",
                        principalColumn: "OrderItemId");
                });

            migrationBuilder.CreateTable(
                name: "PaymentWebhookEvent",
                schema: "commerce",
                columns: table => new
                {
                    WebhookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    ProviderEventId = table.Column<string>(type: "nvarchar(120)", nullable: true),
                    PaymentAttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Verified = table.Column<bool>(type: "bit", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    EventStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    PayloadHash = table.Column<string>(type: "char(64)", nullable: true),
                    SignatureVerifiedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ProcessedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    FailureReasonCode = table.Column<string>(type: "nvarchar(48)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentWebhookEvent", x => x.WebhookId);
                    table.ForeignKey(
                        name: "FK_PaymentWebhookEvent_PaymentAttempt_PaymentAttemptId",
                        column: x => x.PaymentAttemptId,
                        principalSchema: "commerce",
                        principalTable: "PaymentAttempt",
                        principalColumn: "PaymentAttemptId");
                });

            migrationBuilder.CreateTable(
                name: "Refund",
                schema: "commerce",
                columns: table => new
                {
                    RefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PaymentAttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ApprovedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReasonCode = table.Column<string>(type: "nvarchar(48)", nullable: true),
                    RequestedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequestedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    DecisionAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ProviderRefundRef = table.Column<string>(type: "nvarchar(160)", nullable: true),
                    ProcessedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    DecisionReasonRef = table.Column<string>(type: "nvarchar(256)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Refund", x => x.RefundId);
                    table.ForeignKey(
                        name: "FK_Refund_OrderItem_OrderItemId",
                        column: x => x.OrderItemId,
                        principalSchema: "commerce",
                        principalTable: "OrderItem",
                        principalColumn: "OrderItemId");
                    table.ForeignKey(
                        name: "FK_Refund_PaymentAttempt_PaymentAttemptId",
                        column: x => x.PaymentAttemptId,
                        principalSchema: "commerce",
                        principalTable: "PaymentAttempt",
                        principalColumn: "PaymentAttemptId");
                });

            migrationBuilder.CreateTable(
                name: "LedgerTransaction",
                schema: "commerce",
                columns: table => new
                {
                    LedgerTransactionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reference = table.Column<string>(type: "nvarchar(80)", nullable: true),
                    OccurredAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    TransactionType = table.Column<string>(type: "nvarchar(32)", nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(120)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerTransaction", x => x.LedgerTransactionId);
                    table.ForeignKey(
                        name: "FK_LedgerTransaction_OrderHeader_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "commerce",
                        principalTable: "OrderHeader",
                        principalColumn: "OrderId");
                    table.ForeignKey(
                        name: "FK_LedgerTransaction_Refund_RefundId",
                        column: x => x.RefundId,
                        principalSchema: "commerce",
                        principalTable: "Refund",
                        principalColumn: "RefundId");
                });

            migrationBuilder.CreateTable(
                name: "LedgerEntry",
                schema: "commerce",
                columns: table => new
                {
                    LedgerEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LedgerTransactionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrderItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AccountCode = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    Debit = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Credit = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    OccurredAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", nullable: true),
                    EntryMemo = table.Column<string>(type: "nvarchar(255)", nullable: true),
                    ReversalReference = table.Column<string>(type: "nvarchar(120)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerEntry", x => x.LedgerEntryId);
                    table.ForeignKey(
                        name: "FK_LedgerEntry_LedgerTransaction_LedgerTransactionId",
                        column: x => x.LedgerTransactionId,
                        principalSchema: "commerce",
                        principalTable: "LedgerTransaction",
                        principalColumn: "LedgerTransactionId");
                    table.ForeignKey(
                        name: "FK_LedgerEntry_OrderItem_OrderItemId",
                        column: x => x.OrderItemId,
                        principalSchema: "commerce",
                        principalTable: "OrderItem",
                        principalColumn: "OrderItemId");
                    table.ForeignKey(
                        name: "FK_LedgerEntry_Refund_RefundId",
                        column: x => x.RefundId,
                        principalSchema: "commerce",
                        principalTable: "Refund",
                        principalColumn: "RefundId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Entitlement_OrderItemId",
                schema: "commerce",
                table: "Entitlement",
                column: "OrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntry_LedgerTransactionId",
                schema: "commerce",
                table: "LedgerEntry",
                column: "LedgerTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntry_OrderItemId",
                schema: "commerce",
                table: "LedgerEntry",
                column: "OrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntry_RefundId",
                schema: "commerce",
                table: "LedgerEntry",
                column: "RefundId");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerTransaction_OrderId",
                schema: "commerce",
                table: "LedgerTransaction",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerTransaction_Reference",
                schema: "commerce",
                table: "LedgerTransaction",
                column: "Reference",
                unique: true,
                filter: "[Reference] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LedgerTransaction_RefundId",
                schema: "commerce",
                table: "LedgerTransaction",
                column: "RefundId");

            migrationBuilder.CreateIndex(
                name: "IX_OfferClassBatch_OfferId",
                schema: "commerce",
                table: "OfferClassBatch",
                column: "OfferId",
                unique: true,
                filter: "[OfferId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OfferXactPackage_OfferId",
                schema: "commerce",
                table: "OfferXactPackage",
                column: "OfferId",
                unique: true,
                filter: "[OfferId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OfferXactPackage_PackageId",
                schema: "commerce",
                table: "OfferXactPackage",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderHeader_Reference",
                schema: "commerce",
                table: "OrderHeader",
                column: "Reference",
                unique: true,
                filter: "[Reference] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItem_OfferId",
                schema: "commerce",
                table: "OrderItem",
                column: "OfferId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItem_OrderId",
                schema: "commerce",
                table: "OrderItem",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAttempt_OrderId",
                schema: "commerce",
                table: "PaymentAttempt",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentWebhookEvent_PaymentAttemptId",
                schema: "commerce",
                table: "PaymentWebhookEvent",
                column: "PaymentAttemptId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentWebhookEvent_Provider_ProviderEventId",
                schema: "commerce",
                table: "PaymentWebhookEvent",
                columns: new[] { "Provider", "ProviderEventId" },
                unique: true,
                filter: "[Provider] IS NOT NULL AND [ProviderEventId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Refund_OrderItemId",
                schema: "commerce",
                table: "Refund",
                column: "OrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_Refund_PaymentAttemptId",
                schema: "commerce",
                table: "Refund",
                column: "PaymentAttemptId");

            migrationBuilder.CreateIndex(
                name: "IX_XactPackage_Code",
                schema: "commerce",
                table: "XactPackage",
                column: "Code",
                unique: true,
                filter: "[Code] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Entitlement",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "LedgerEntry",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "OfferClassBatch",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "OfferXactPackage",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "PaymentWebhookEvent",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "LedgerTransaction",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "XactPackage",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "Refund",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "OrderItem",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "PaymentAttempt",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "Offer",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "OrderHeader",
                schema: "commerce");
        }
    }
}
