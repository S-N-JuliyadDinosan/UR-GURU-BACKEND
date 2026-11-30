using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M018_StudentCodesGuardiansAndConsent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StudentCode",
                schema: "profiles",
                table: "StudentProfiles",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            // Backfill readable codes for existing students (ST-0001…) before the unique index is created.
            migrationBuilder.Sql("""
                WITH ordered AS (
                    SELECT Id, ROW_NUMBER() OVER (ORDER BY CreatedAtUtc, Id) AS n
                    FROM profiles.StudentProfiles
                )
                UPDATE sp SET StudentCode = CONCAT('ST-', RIGHT(CONCAT('0000', CAST(o.n AS varchar(10))),
                    CASE WHEN o.n > 9999 THEN LEN(CAST(o.n AS varchar(10))) ELSE 4 END))
                FROM profiles.StudentProfiles sp JOIN ordered o ON o.Id = sp.Id;
                """);

            migrationBuilder.CreateTable(
                name: "GuardianContacts",
                schema: "profiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FullNameEncrypted = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    RelationshipCode = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    PhoneEncrypted = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                    EmailEncrypted = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                    PreferredContactMethod = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    IsPrimary = table.Column<bool>(type: "bit", nullable: false),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ConsentContactStatus = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RemovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuardianContacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GuardianContacts_StudentProfiles_StudentProfileId",
                        column: x => x.StudentProfileId,
                        principalSchema: "profiles",
                        principalTable: "StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ConsentRecords",
                schema: "profiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GuardianContactId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PurposeCode = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    PolicyVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CapturedByMethod = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    EvidenceRef = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ConsentStatus = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    RecordedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevocationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsentRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConsentRecords_GuardianContacts_GuardianContactId",
                        column: x => x.GuardianContactId,
                        principalSchema: "profiles",
                        principalTable: "GuardianContacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConsentRecords_StudentProfiles_StudentProfileId",
                        column: x => x.StudentProfileId,
                        principalSchema: "profiles",
                        principalTable: "StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConsentRecords_Users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StudentProfiles_StudentCode",
                schema: "profiles",
                table: "StudentProfiles",
                column: "StudentCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRecords_GuardianContactId_PurposeCode_ConsentStatus",
                schema: "profiles",
                table: "ConsentRecords",
                columns: new[] { "GuardianContactId", "PurposeCode", "ConsentStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRecords_RecordedByUserId",
                schema: "profiles",
                table: "ConsentRecords",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRecords_StudentProfileId",
                schema: "profiles",
                table: "ConsentRecords",
                column: "StudentProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_GuardianContacts_StudentProfileId_RemovedAtUtc",
                schema: "profiles",
                table: "GuardianContacts",
                columns: new[] { "StudentProfileId", "RemovedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsentRecords",
                schema: "profiles");

            migrationBuilder.DropTable(
                name: "GuardianContacts",
                schema: "profiles");

            migrationBuilder.DropIndex(
                name: "IX_StudentProfiles_StudentCode",
                schema: "profiles",
                table: "StudentProfiles");

            migrationBuilder.DropColumn(
                name: "StudentCode",
                schema: "profiles",
                table: "StudentProfiles");
        }
    }
}
