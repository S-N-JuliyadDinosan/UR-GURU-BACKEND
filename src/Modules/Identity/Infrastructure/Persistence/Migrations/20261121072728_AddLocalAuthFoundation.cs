using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLocalAuthFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF NOT EXISTS (SELECT 1 FROM [identity].[Role] WHERE [Code] = 'Student') INSERT INTO [identity].[Role] ([RoleId], [Code], [Description], [IsActive]) VALUES ('11111111-1111-4111-8111-111111111111', 'Student', 'Student account', 1);");
            migrationBuilder.Sql("IF NOT EXISTS (SELECT 1 FROM [identity].[Role] WHERE [Code] = 'Teacher') INSERT INTO [identity].[Role] ([RoleId], [Code], [Description], [IsActive]) VALUES ('22222222-2222-4222-8222-222222222222', 'Teacher', 'Teacher account', 1);");
            migrationBuilder.Sql("IF NOT EXISTS (SELECT 1 FROM [identity].[Role] WHERE [Code] = 'Admin') INSERT INTO [identity].[Role] ([RoleId], [Code], [Description], [IsActive]) VALUES ('33333333-3333-4333-8333-333333333333', 'Admin', 'Administrator account', 1);");
            migrationBuilder.CreateTable(
                name: "AuthChallenge",
                schema: "identity",
                columns: table => new
                {
                    ChallengeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CodeHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConsumedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuthChallenge", x => x.ChallengeId);
                    table.ForeignKey(
                        name: "FK_AuthChallenge_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "AuthSession",
                schema: "identity",
                columns: table => new
                {
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RefreshTokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastUsedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeviceLabel = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuthSession", x => x.SessionId);
                    table.ForeignKey(
                        name: "FK_AuthSession_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "MfaCredential",
                schema: "identity",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProtectedSecret = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EnabledAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MfaCredential", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_MfaCredential_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "MfaRecoveryCode",
                schema: "identity",
                columns: table => new
                {
                    RecoveryCodeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CodeHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    UsedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MfaRecoveryCode", x => x.RecoveryCodeId);
                    table.ForeignKey(
                        name: "FK_MfaRecoveryCode_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuthChallenge_UserId_Purpose_CreatedAt",
                schema: "identity",
                table: "AuthChallenge",
                columns: new[] { "UserId", "Purpose", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AuthSession_RefreshTokenHash",
                schema: "identity",
                table: "AuthSession",
                column: "RefreshTokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuthSession_UserId_RevokedAt",
                schema: "identity",
                table: "AuthSession",
                columns: new[] { "UserId", "RevokedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_MfaRecoveryCode_UserId_CodeHash",
                schema: "identity",
                table: "MfaRecoveryCode",
                columns: new[] { "UserId", "CodeHash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuthChallenge",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "AuthSession",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "MfaCredential",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "MfaRecoveryCode",
                schema: "identity");
        }
    }
}
