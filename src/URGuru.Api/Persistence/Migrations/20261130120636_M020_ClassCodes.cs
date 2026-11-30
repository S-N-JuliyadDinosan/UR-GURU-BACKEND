using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M020_ClassCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClassCode",
                schema: "classes",
                table: "ClassOfferings",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            // Backfill readable codes for existing class offerings (CO-0001…) before the unique index is created.
            migrationBuilder.Sql("""
                WITH ordered AS (
                    SELECT Id, ROW_NUMBER() OVER (ORDER BY CreatedAtUtc, Id) AS n
                    FROM classes.ClassOfferings
                )
                UPDATE co SET ClassCode = CONCAT(CO-, RIGHT(CONCAT(0000, CAST(o.n AS varchar(10))),
                    CASE WHEN o.n > 9999 THEN LEN(CAST(o.n AS varchar(10))) ELSE 4 END))
                FROM classes.ClassOfferings co JOIN ordered o ON o.Id = co.Id;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ClassOfferings_ClassCode",
                schema: "classes",
                table: "ClassOfferings",
                column: "ClassCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ClassOfferings_ClassCode",
                schema: "classes",
                table: "ClassOfferings");

            migrationBuilder.DropColumn(
                name: "ClassCode",
                schema: "classes",
                table: "ClassOfferings");
        }
    }
}
