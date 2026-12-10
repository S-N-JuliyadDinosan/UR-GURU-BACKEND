using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class M002_ClassesPricingAndEnrollment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "classes");

            migrationBuilder.EnsureSchema(
                name: "commerce");

            migrationBuilder.CreateTable(
                name: "ClassOfferings",
                schema: "classes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Grade = table.Column<int>(type: "int", nullable: false),
                    Medium = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassOfferings", x => x.Id);
                    table.CheckConstraint("CK_ClassOfferings_Grade", "[Grade] IN (12, 13)");
                    table.ForeignKey(
                        name: "FK_ClassOfferings_TeacherProfiles_TeacherProfileId",
                        column: x => x.TeacherProfileId,
                        principalSchema: "profiles",
                        principalTable: "TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PricingPolicies",
                schema: "commerce",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HourlyRate = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CommissionPercentage = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    MaximumBatchCapacity = table.Column<int>(type: "int", nullable: false, defaultValue: 20),
                    EffectiveFromUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EffectiveToUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedByAdminId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PricingPolicies", x => x.Id);
                    table.CheckConstraint("CK_PricingPolicies_Capacity", "[MaximumBatchCapacity] BETWEEN 1 AND 20");
                    table.CheckConstraint("CK_PricingPolicies_Commission", "[CommissionPercentage] BETWEEN 0 AND 100");
                    table.CheckConstraint("CK_PricingPolicies_HourlyRate", "[HourlyRate] >= 0");
                    table.ForeignKey(
                        name: "FK_PricingPolicies_Users_CreatedByAdminId",
                        column: x => x.CreatedByAdminId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClassBatches",
                schema: "classes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClassOfferingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Capacity = table.Column<int>(type: "int", nullable: false, defaultValue: 20),
                    Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassBatches", x => x.Id);
                    table.CheckConstraint("CK_ClassBatches_Capacity", "[Capacity] BETWEEN 1 AND 20");
                    table.ForeignKey(
                        name: "FK_ClassBatches_ClassOfferings_ClassOfferingId",
                        column: x => x.ClassOfferingId,
                        principalSchema: "classes",
                        principalTable: "ClassOfferings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClassSubjects",
                schema: "classes",
                columns: table => new
                {
                    ClassOfferingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassSubjects", x => new { x.ClassOfferingId, x.SubjectId });
                    table.ForeignKey(
                        name: "FK_ClassSubjects_ClassOfferings_ClassOfferingId",
                        column: x => x.ClassOfferingId,
                        principalSchema: "classes",
                        principalTable: "ClassOfferings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ClassSubjects_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalSchema: "catalog",
                        principalTable: "Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BatchSchedules",
                schema: "classes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DayOfWeek = table.Column<int>(type: "int", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    TimeZoneId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, defaultValue: "Asia/Colombo"),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BatchSchedules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BatchSchedules_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalSchema: "classes",
                        principalTable: "ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BatchSeatReservations",
                schema: "classes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BatchSeatReservations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BatchSeatReservations_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalSchema: "classes",
                        principalTable: "ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BatchSeatReservations_StudentProfiles_StudentId",
                        column: x => x.StudentId,
                        principalSchema: "profiles",
                        principalTable: "StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Enrollments",
                schema: "classes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    AccessStartsAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AccessEndsAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EnrolledAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Enrollments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Enrollments_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalSchema: "classes",
                        principalTable: "ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Enrollments_StudentProfiles_StudentId",
                        column: x => x.StudentId,
                        principalSchema: "profiles",
                        principalTable: "StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BatchSchedules_BatchId_DayOfWeek",
                schema: "classes",
                table: "BatchSchedules",
                columns: new[] { "BatchId", "DayOfWeek" });

            migrationBuilder.CreateIndex(
                name: "IX_BatchSeatReservations_BatchId_Status_ExpiresAtUtc",
                schema: "classes",
                table: "BatchSeatReservations",
                columns: new[] { "BatchId", "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_BatchSeatReservations_StudentId",
                schema: "classes",
                table: "BatchSeatReservations",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassBatches_ClassOfferingId_Status",
                schema: "classes",
                table: "ClassBatches",
                columns: new[] { "ClassOfferingId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassOfferings_Status_Grade_Medium",
                schema: "classes",
                table: "ClassOfferings",
                columns: new[] { "Status", "Grade", "Medium" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassOfferings_TeacherProfileId",
                schema: "classes",
                table: "ClassOfferings",
                column: "TeacherProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassSubjects_SubjectId",
                schema: "classes",
                table: "ClassSubjects",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_BatchId_StudentId_Status",
                schema: "classes",
                table: "Enrollments",
                columns: new[] { "BatchId", "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_OrderId",
                schema: "classes",
                table: "Enrollments",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_StudentId",
                schema: "classes",
                table: "Enrollments",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_PricingPolicies_CreatedByAdminId",
                schema: "commerce",
                table: "PricingPolicies",
                column: "CreatedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_PricingPolicies_IsActive_EffectiveFromUtc",
                schema: "commerce",
                table: "PricingPolicies",
                columns: new[] { "IsActive", "EffectiveFromUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BatchSchedules",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "BatchSeatReservations",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "ClassSubjects",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "Enrollments",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "PricingPolicies",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "ClassBatches",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "ClassOfferings",
                schema: "classes");
        }
    }
}
