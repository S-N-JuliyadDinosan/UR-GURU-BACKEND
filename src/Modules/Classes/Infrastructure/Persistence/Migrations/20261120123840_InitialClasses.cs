using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace URGuru.Modules.Classes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialClasses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "classes");

            migrationBuilder.CreateTable(
                name: "Attendance",
                schema: "classes",
                columns: table => new
                {
                    AttendanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    JoinedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    LeftAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    AttendanceSource = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CorrectedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CorrectionReason = table.Column<string>(type: "nvarchar(200)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attendance", x => x.AttendanceId);
                });

            migrationBuilder.CreateTable(
                name: "ClassOffering",
                schema: "classes",
                columns: table => new
                {
                    ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SyllabusId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    DescriptionRef = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    TrialAvailable = table.Column<bool>(type: "bit", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassOffering", x => x.ClassId);
                });

            migrationBuilder.CreateTable(
                name: "ClassBatch",
                schema: "classes",
                columns: table => new
                {
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Capacity = table.Column<int>(type: "int", nullable: true),
                    PriceAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Currency = table.Column<string>(type: "char(3)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    EnrollmentOpensAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    EnrollmentClosesAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    Timezone = table.Column<string>(type: "nvarchar(64)", nullable: true),
                    TrialCapacity = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassBatch", x => x.BatchId);
                    table.ForeignKey(
                        name: "FK_ClassBatch_ClassOffering_ClassId",
                        column: x => x.ClassId,
                        principalSchema: "classes",
                        principalTable: "ClassOffering",
                        principalColumn: "ClassId");
                });

            migrationBuilder.CreateTable(
                name: "DemoVideo",
                schema: "classes",
                columns: table => new
                {
                    DemoVideoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MediaAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", nullable: true),
                    MediumCode = table.Column<string>(type: "nvarchar(8)", nullable: true),
                    ReviewStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    DurationSeconds = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DemoVideo", x => x.DemoVideoId);
                    table.ForeignKey(
                        name: "FK_DemoVideo_ClassOffering_ClassId",
                        column: x => x.ClassId,
                        principalSchema: "classes",
                        principalTable: "ClassOffering",
                        principalColumn: "ClassId");
                });

            migrationBuilder.CreateTable(
                name: "ClassSchedule",
                schema: "classes",
                columns: table => new
                {
                    ScheduleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Weekday = table.Column<byte>(type: "tinyint", nullable: true),
                    LocalStart = table.Column<TimeOnly>(type: "time", nullable: true),
                    Timezone = table.Column<string>(type: "nvarchar(64)", nullable: true),
                    LocalEnd = table.Column<TimeOnly>(type: "time", nullable: true),
                    EffectiveFromDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EffectiveToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassSchedule", x => x.ScheduleId);
                    table.ForeignKey(
                        name: "FK_ClassSchedule_ClassBatch_BatchId",
                        column: x => x.BatchId,
                        principalSchema: "classes",
                        principalTable: "ClassBatch",
                        principalColumn: "BatchId");
                });

            migrationBuilder.CreateTable(
                name: "Enrollment",
                schema: "classes",
                columns: table => new
                {
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EntitlementId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ActivatedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    AccessEndsAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    CancellationReasonCode = table.Column<string>(type: "nvarchar(48)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Enrollment", x => x.EnrollmentId);
                    table.ForeignKey(
                        name: "FK_Enrollment_ClassBatch_BatchId",
                        column: x => x.BatchId,
                        principalSchema: "classes",
                        principalTable: "ClassBatch",
                        principalColumn: "BatchId");
                });

            migrationBuilder.CreateTable(
                name: "SeatHold",
                schema: "classes",
                columns: table => new
                {
                    SeatHoldId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    HeldAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    ReleasedAt = table.Column<DateTime>(type: "datetime", nullable: true),
                    HoldReasonCode = table.Column<string>(type: "nvarchar(40)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeatHold", x => x.SeatHoldId);
                    table.ForeignKey(
                        name: "FK_SeatHold_ClassBatch_BatchId",
                        column: x => x.BatchId,
                        principalSchema: "classes",
                        principalTable: "ClassBatch",
                        principalColumn: "BatchId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClassBatch_ClassId",
                schema: "classes",
                table: "ClassBatch",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassSchedule_BatchId",
                schema: "classes",
                table: "ClassSchedule",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_DemoVideo_ClassId",
                schema: "classes",
                table: "DemoVideo",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_Enrollment_BatchId",
                schema: "classes",
                table: "Enrollment",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_SeatHold_BatchId",
                schema: "classes",
                table: "SeatHold",
                column: "BatchId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Attendance",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "ClassSchedule",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "DemoVideo",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "Enrollment",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "SeatHold",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "ClassBatch",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "ClassOffering",
                schema: "classes");
        }
    }
}
