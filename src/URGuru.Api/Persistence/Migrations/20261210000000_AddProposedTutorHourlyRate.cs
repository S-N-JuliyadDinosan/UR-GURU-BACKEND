using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace URGuru.Api.Persistence.Migrations;

[DbContext(typeof(URGuruDbContext))]
[Migration("20261210000000_AddProposedTutorHourlyRate")]
public sealed class AddProposedTutorHourlyRate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<int>("ProposedHourlyRate", "ClassOfferings", schema: "classes", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("ProposedHourlyRate", "ClassOfferings", schema: "classes");
}
