using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M009_DiscoveryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ClassSubjects_SubjectId",
                schema: "classes",
                table: "ClassSubjects");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherProfiles_VerificationStatus_Id",
                schema: "profiles",
                table: "TeacherProfiles",
                columns: new[] { "VerificationStatus", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassSubjects_SubjectId_ClassOfferingId",
                schema: "classes",
                table: "ClassSubjects",
                columns: new[] { "SubjectId", "ClassOfferingId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassOfferings_TeacherProfileId_Status",
                schema: "classes",
                table: "ClassOfferings",
                columns: new[] { "TeacherProfileId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TeacherProfiles_VerificationStatus_Id",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropIndex(
                name: "IX_ClassSubjects_SubjectId_ClassOfferingId",
                schema: "classes",
                table: "ClassSubjects");

            migrationBuilder.DropIndex(
                name: "IX_ClassOfferings_TeacherProfileId_Status",
                schema: "classes",
                table: "ClassOfferings");

            migrationBuilder.CreateIndex(
                name: "IX_ClassSubjects_SubjectId",
                schema: "classes",
                table: "ClassSubjects",
                column: "SubjectId");
        }
    }
}
