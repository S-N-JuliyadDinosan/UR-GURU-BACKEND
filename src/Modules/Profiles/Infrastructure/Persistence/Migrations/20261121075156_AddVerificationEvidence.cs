using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Profiles.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVerificationEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VerificationEvidence",
                schema: "profiles",
                columns: table => new
                {
                    EvidenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherVerificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IdentityCheckId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UploadId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvidenceType = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    UploadedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VerificationEvidence", x => x.EvidenceId);
                    table.CheckConstraint("CK_VerificationEvidence_OneOwner", "([TeacherVerificationId] IS NOT NULL AND [IdentityCheckId] IS NULL) OR ([TeacherVerificationId] IS NULL AND [IdentityCheckId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_VerificationEvidence_IdentityCheck_IdentityCheckId",
                        column: x => x.IdentityCheckId,
                        principalSchema: "profiles",
                        principalTable: "IdentityCheck",
                        principalColumn: "IdentityCheckId");
                    table.ForeignKey(
                        name: "FK_VerificationEvidence_TeacherVerification_TeacherVerificationId",
                        column: x => x.TeacherVerificationId,
                        principalSchema: "profiles",
                        principalTable: "TeacherVerification",
                        principalColumn: "VerificationId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_VerificationEvidence_IdentityCheckId",
                schema: "profiles",
                table: "VerificationEvidence",
                column: "IdentityCheckId");

            migrationBuilder.CreateIndex(
                name: "IX_VerificationEvidence_TeacherVerificationId",
                schema: "profiles",
                table: "VerificationEvidence",
                column: "TeacherVerificationId");

            migrationBuilder.CreateIndex(
                name: "IX_VerificationEvidence_UploadId",
                schema: "profiles",
                table: "VerificationEvidence",
                column: "UploadId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VerificationEvidence",
                schema: "profiles");
        }
    }
}
