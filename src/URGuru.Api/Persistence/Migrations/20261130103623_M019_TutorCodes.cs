using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M019_TutorCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TeacherCode",
                schema: "profiles",
                table: "TeacherProfiles",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            // Backfill readable codes for existing tutors (TE-0001…) before the unique index is created.
            migrationBuilder.Sql("""
                WITH ordered AS (
                    SELECT Id, ROW_NUMBER() OVER (ORDER BY CreatedAtUtc, Id) AS n
                    FROM profiles.TeacherProfiles
                )
                UPDATE tp SET TeacherCode = CONCAT(TE-, RIGHT(CONCAT(0000, CAST(o.n AS varchar(10))),
                    CASE WHEN o.n > 9999 THEN LEN(CAST(o.n AS varchar(10))) ELSE 4 END))
                FROM profiles.TeacherProfiles tp JOIN ordered o ON o.Id = tp.Id;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_TeacherProfiles_TeacherCode",
                schema: "profiles",
                table: "TeacherProfiles",
                column: "TeacherCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TeacherProfiles_TeacherCode",
                schema: "profiles",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "TeacherCode",
                schema: "profiles",
                table: "TeacherProfiles");
        }
    }
}
