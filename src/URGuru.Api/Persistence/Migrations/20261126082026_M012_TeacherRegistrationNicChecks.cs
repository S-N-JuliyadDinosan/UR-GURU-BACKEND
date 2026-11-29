using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M012_TeacherRegistrationNicChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ContactNumber",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateOnly>(
                name: "DateOfBirth",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DistrictCity",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "NicCheckStatus",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "NotChecked");

            migrationBuilder.AddColumn<bool>(
                name: "PossibleNicDuplicate",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ContactNumber",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "DateOfBirth",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "DistrictCity",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "NicCheckStatus",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "PossibleNicDuplicate",
                schema: "profiles",
                table: "TeacherProfiles");
        }
    }
}
