using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M017_TeacherPublicationAndStudentExamOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerStudentId",
                schema: "xact",
                table: "XactExams",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPubliclyListed",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "IX_XactExams_OwnerStudentId",
                schema: "xact",
                table: "XactExams",
                column: "OwnerStudentId");

            migrationBuilder.AddForeignKey(
                name: "FK_XactExams_StudentProfiles_OwnerStudentId",
                schema: "xact",
                table: "XactExams",
                column: "OwnerStudentId",
                principalSchema: "profiles",
                principalTable: "StudentProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_XactExams_StudentProfiles_OwnerStudentId",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropIndex(
                name: "IX_XactExams_OwnerStudentId",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "OwnerStudentId",
                schema: "xact",
                table: "XactExams");

            migrationBuilder.DropColumn(
                name: "IsPubliclyListed",
                schema: "profiles",
                table: "TeacherProfiles");
        }
    }
}
