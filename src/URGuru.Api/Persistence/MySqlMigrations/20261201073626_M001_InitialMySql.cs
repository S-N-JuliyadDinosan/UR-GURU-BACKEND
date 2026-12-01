using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace URGuru.Api.Persistence.MySqlMigrations
{
    /// <inheritdoc />
    public partial class M001_InitialMySql : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "catalog_Streams",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Code = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_Streams", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "catalog_Subjects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Code = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_Subjects", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "identity_Roles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Description = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true),
                    Name = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true),
                    NormalizedName = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "longtext", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_Roles", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "identity_Users",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    FullName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    SuspendedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    SuspensionReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    UserName = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true),
                    NormalizedUserName = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true),
                    Email = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true),
                    NormalizedEmail = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true),
                    EmailConfirmed = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    PasswordHash = table.Column<string>(type: "longtext", nullable: true),
                    SecurityStamp = table.Column<string>(type: "longtext", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "longtext", nullable: true),
                    PhoneNumber = table.Column<string>(type: "longtext", nullable: true),
                    PhoneNumberConfirmed = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    LockoutEnd = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_Users", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "notifications_Announcements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false),
                    Audience = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RecipientCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notifications_Announcements", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "notifications_PlatformSettings",
                columns: table => new
                {
                    Key = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Value = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notifications_PlatformSettings", x => x.Key);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "notifications_TutorMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SenderUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    FromAdmin = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Body = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ReadAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notifications_TutorMessages", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "payouts_FinancialLedgerEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TransactionGroupId = table.Column<Guid>(type: "char(36)", nullable: false),
                    EntryType = table.Column<int>(type: "int", nullable: false),
                    AccountCode = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    DebitAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 0m),
                    CreditAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 0m),
                    CurrencyCode = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false, defaultValue: "LKR"),
                    SourceType = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    SourceId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payouts_FinancialLedgerEntries", x => x.Id);
                    table.CheckConstraint("CK_Ledger_Credit", "`CreditAmount` >= 0");
                    table.CheckConstraint("CK_Ledger_Debit", "`DebitAmount` >= 0");
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "xact_ExternalQuestionSources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ProviderCode = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    DisplayName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    PermissionStatus = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    PermissionReference = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    PermissionReviewedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    AllowedCachingPolicy = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_xact_ExternalQuestionSources", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "catalog_StreamSubjects",
                columns: table => new
                {
                    StreamId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                    IsMandatory = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_StreamSubjects", x => new { x.StreamId, x.SubjectId });
                    table.ForeignKey(
                        name: "FK_catalog_StreamSubjects_catalog_Streams_StreamId",
                        column: x => x.StreamId,
                        principalTable: "catalog_Streams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_catalog_StreamSubjects_catalog_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "catalog_Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "catalog_SyllabusVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                    VersionName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    EffectiveYear = table.Column<int>(type: "int", nullable: false),
                    IsCurrent = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_SyllabusVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_catalog_SyllabusVersions_catalog_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "catalog_Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "identity_RoleClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    RoleId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClaimType = table.Column<string>(type: "longtext", nullable: true),
                    ClaimValue = table.Column<string>(type: "longtext", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_RoleClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_identity_RoleClaims_identity_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "identity_Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "audit_AuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ActionType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    EntityType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    EntityId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    BeforeData = table.Column<string>(type: "longtext", nullable: true),
                    AfterData = table.Column<string>(type: "longtext", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CorrelationId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    IpAddress = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_AuditLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_audit_AuditLogs_identity_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "commerce_PricingPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    HourlyRate = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CommissionPercentage = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    MaximumBatchCapacity = table.Column<int>(type: "int", nullable: false, defaultValue: 20),
                    EffectiveFromUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EffectiveToUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: true),
                    CreatedByAdminId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commerce_PricingPolicies", x => x.Id);
                    table.CheckConstraint("CK_PricingPolicies_Capacity", "`MaximumBatchCapacity` BETWEEN 1 AND 20");
                    table.CheckConstraint("CK_PricingPolicies_Commission", "`CommissionPercentage` BETWEEN 0 AND 100");
                    table.CheckConstraint("CK_PricingPolicies_HourlyRate", "`HourlyRate` >= 0");
                    table.ForeignKey(
                        name: "FK_commerce_PricingPolicies_identity_Users_CreatedByAdminId",
                        column: x => x.CreatedByAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "community_ForumPosts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Title = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false),
                    Content = table.Column<string>(type: "varchar(10000)", maxLength: 10000, nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_community_ForumPosts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_community_ForumPosts_catalog_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "catalog_Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_community_ForumPosts_identity_Users_AuthorUserId",
                        column: x => x.AuthorUserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "identity_EmailVerificationOtps",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Purpose = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Nonce = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CodeHash = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    FailedAttempts = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ConsumedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    InvalidatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_EmailVerificationOtps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_identity_EmailVerificationOtps_identity_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "identity_UserClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClaimType = table.Column<string>(type: "longtext", nullable: true),
                    ClaimValue = table.Column<string>(type: "longtext", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_UserClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_identity_UserClaims_identity_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "identity_UserLogins",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "varchar(255)", nullable: false),
                    ProviderKey = table.Column<string>(type: "varchar(255)", nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "longtext", nullable: true),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_UserLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_identity_UserLogins_identity_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "identity_UserRoles",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    RoleId = table.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_UserRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_identity_UserRoles_identity_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "identity_Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_identity_UserRoles_identity_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "identity_UserSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    RefreshTokenHash = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: false),
                    SecurityStampHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ReplacedBySessionId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_UserSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_identity_UserSessions_identity_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "identity_UserTokens",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    LoginProvider = table.Column<string>(type: "varchar(255)", nullable: false),
                    Name = table.Column<string>(type: "varchar(255)", nullable: false),
                    Value = table.Column<string>(type: "longtext", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_identity_UserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_identity_UserTokens_identity_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "notifications_Notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Type = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Message = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    RelatedEntityType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    RelatedEntityId = table.Column<Guid>(type: "char(36)", nullable: true),
                    IsRead = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ReadAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notifications_Notifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_notifications_Notifications_identity_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "profiles_StudentProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentCode = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    Grade = table.Column<int>(type: "int", nullable: false),
                    Medium = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    StreamId = table.Column<Guid>(type: "char(36)", nullable: false),
                    School = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    District = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles_StudentProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_profiles_StudentProfiles_catalog_Streams_StreamId",
                        column: x => x.StreamId,
                        principalTable: "catalog_Streams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profiles_StudentProfiles_identity_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "profiles_TeacherProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherCode = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    Headline = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Bio = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    NicNumber = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: true),
                    ContactNumber = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    DistrictCity = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    NicCheckStatus = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    PossibleNicDuplicate = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    ApplicationStage = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    CurrentOccupation = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    ExperienceMonths = table.Column<int>(type: "int", nullable: true),
                    TeachingMedium = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    ApplicationSubmittedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    InformationRequest = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    ApplicationVersion = table.Column<int>(type: "int", nullable: false),
                    VerificationStatus = table.Column<int>(type: "int", nullable: false),
                    IsPubliclyListed = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ClosureReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    VerifiedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    VerifiedByAdminId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles_TeacherProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherProfiles_identity_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherProfiles_identity_Users_VerifiedByAdminId",
                        column: x => x.VerifiedByAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "safeguarding_SupportCases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ReporterUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CaseType = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Priority = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Subject = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    AssignedAdminId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_safeguarding_SupportCases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_safeguarding_SupportCases_identity_Users_AssignedAdminId",
                        column: x => x.AssignedAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_safeguarding_SupportCases_identity_Users_ReporterUserId",
                        column: x => x.ReporterUserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "catalog_Topics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    SyllabusVersionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    UnitNumber = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    OrderIndex = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_Topics", x => x.Id);
                    table.ForeignKey(
                        name: "FK_catalog_Topics_catalog_SyllabusVersions_SyllabusVersionId",
                        column: x => x.SyllabusVersionId,
                        principalTable: "catalog_SyllabusVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "community_ForumComments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ForumPostId = table.Column<Guid>(type: "char(36)", nullable: false),
                    AuthorUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ParentCommentId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Content = table.Column<string>(type: "varchar(5000)", maxLength: 5000, nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_community_ForumComments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_community_ForumComments_community_ForumComments_ParentCommen~",
                        column: x => x.ParentCommentId,
                        principalTable: "community_ForumComments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_community_ForumComments_community_ForumPosts_ForumPostId",
                        column: x => x.ForumPostId,
                        principalTable: "community_ForumPosts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_community_ForumComments_identity_Users_AuthorUserId",
                        column: x => x.AuthorUserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "catalog_StudentSubjects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                    EnrolledAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_StudentSubjects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_catalog_StudentSubjects_catalog_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "catalog_Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_catalog_StudentSubjects_profiles_StudentProfiles_StudentProf~",
                        column: x => x.StudentProfileId,
                        principalTable: "profiles_StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "profiles_GuardianContacts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    FullNameEncrypted = table.Column<string>(type: "varchar(1024)", maxLength: 1024, nullable: false),
                    RelationshipCode = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false),
                    PhoneEncrypted = table.Column<string>(type: "varchar(1024)", maxLength: 1024, nullable: true),
                    EmailEncrypted = table.Column<string>(type: "varchar(1024)", maxLength: 1024, nullable: true),
                    PreferredContactMethod = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false),
                    IsPrimary = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    VerifiedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ConsentContactStatus = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RemovedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    SuspendedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    SuspensionReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles_GuardianContacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_profiles_GuardianContacts_profiles_StudentProfiles_StudentPr~",
                        column: x => x.StudentProfileId,
                        principalTable: "profiles_StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "classes_ClassOfferings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClassCode = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    Grade = table.Column<int>(type: "int", nullable: false),
                    Medium = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ChangesRequested = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    ChangesRequestedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classes_ClassOfferings", x => x.Id);
                    table.CheckConstraint("CK_ClassOfferings_Grade", "`Grade` IN (12, 13)");
                    table.ForeignKey(
                        name: "FK_classes_ClassOfferings_profiles_TeacherProfiles_TeacherProfi~",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "payouts_TeacherPayouts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false, defaultValue: "LKR"),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ApprovedByAdminId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ProcessedByAdminId = table.Column<Guid>(type: "char(36)", nullable: true),
                    BankReference = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    ProcessedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payouts_TeacherPayouts", x => x.Id);
                    table.CheckConstraint("CK_TeacherPayouts_Amount", "`Amount` > 0");
                    table.ForeignKey(
                        name: "FK_payouts_TeacherPayouts_identity_Users_ApprovedByAdminId",
                        column: x => x.ApprovedByAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payouts_TeacherPayouts_identity_Users_ProcessedByAdminId",
                        column: x => x.ProcessedByAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payouts_TeacherPayouts_profiles_TeacherProfiles_TeacherProfi~",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "profiles_TeacherApplicationReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ReviewedByAdminId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Decision = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    Reason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles_TeacherApplicationReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherApplicationReviews_identity_Users_ReviewedBy~",
                        column: x => x.ReviewedByAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherApplicationReviews_profiles_TeacherProfiles_~",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "profiles_TeacherApplicationSubjects",
                columns: table => new
                {
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubjectId = table.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles_TeacherApplicationSubjects", x => new { x.TeacherProfileId, x.SubjectId });
                    table.ForeignKey(
                        name: "FK_profiles_TeacherApplicationSubjects_catalog_Subjects_Subject~",
                        column: x => x.SubjectId,
                        principalTable: "catalog_Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherApplicationSubjects_profiles_TeacherProfiles~",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "profiles_TeacherFinalReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ReviewedByAdminId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Decision = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    NotificationStatus = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles_TeacherFinalReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherFinalReviews_identity_Users_ReviewedByAdminId",
                        column: x => x.ReviewedByAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherFinalReviews_profiles_TeacherProfiles_Teache~",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "profiles_TeacherIdentityDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    DocumentType = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    SecureStorageKey = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    ContentType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    FileSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles_TeacherIdentityDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherIdentityDocuments_profiles_TeacherProfiles_T~",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "profiles_TeacherInterviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ScheduledByHrId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ScheduledAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    MeetLink = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    Result = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    ResultByHrId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ResultAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    NotificationStatus = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles_TeacherInterviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherInterviews_identity_Users_ResultByHrId",
                        column: x => x.ResultByHrId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherInterviews_identity_Users_ScheduledByHrId",
                        column: x => x.ScheduledByHrId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherInterviews_profiles_TeacherProfiles_TeacherP~",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "profiles_TeacherVerificationReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ReviewedByAdminId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ReviewNotes = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles_TeacherVerificationReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherVerificationReviews_identity_Users_ReviewedB~",
                        column: x => x.ReviewedByAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profiles_TeacherVerificationReviews_profiles_TeacherProfiles~",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "xact_XactExams",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ExamType = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    SubjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Medium = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    OwnerTeacherId = table.Column<Guid>(type: "char(36)", nullable: true),
                    OwnerStudentId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    QuestionCount = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_xact_XactExams", x => x.Id);
                    table.CheckConstraint("CK_XactExams_Duration", "`DurationMinutes` > 0");
                    table.CheckConstraint("CK_XactExams_Questions", "`QuestionCount` >= 0");
                    table.ForeignKey(
                        name: "FK_xact_XactExams_catalog_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "catalog_Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_xact_XactExams_profiles_StudentProfiles_OwnerStudentId",
                        column: x => x.OwnerStudentId,
                        principalTable: "profiles_StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_xact_XactExams_profiles_TeacherProfiles_OwnerTeacherId",
                        column: x => x.OwnerTeacherId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "safeguarding_SupportCaseActions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    SupportCaseId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ActionType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Notes = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_safeguarding_SupportCaseActions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_safeguarding_SupportCaseActions_identity_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_safeguarding_SupportCaseActions_safeguarding_SupportCases_Su~",
                        column: x => x.SupportCaseId,
                        principalTable: "safeguarding_SupportCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "community_ForumReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ReportedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ForumPostId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ForumCommentId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Reason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ReviewedByAdminId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_community_ForumReports", x => x.Id);
                    table.CheckConstraint("CK_ForumReports_Target", "(`ForumPostId` IS NOT NULL AND `ForumCommentId` IS NULL) OR (`ForumPostId` IS NULL AND `ForumCommentId` IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_community_ForumReports_community_ForumComments_ForumCommentId",
                        column: x => x.ForumCommentId,
                        principalTable: "community_ForumComments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_community_ForumReports_community_ForumPosts_ForumPostId",
                        column: x => x.ForumPostId,
                        principalTable: "community_ForumPosts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_community_ForumReports_identity_Users_ReportedByUserId",
                        column: x => x.ReportedByUserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_community_ForumReports_identity_Users_ReviewedByAdminId",
                        column: x => x.ReviewedByAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "profiles_ConsentRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    GuardianContactId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PurposeCode = table.Column<string>(type: "varchar(48)", maxLength: 48, nullable: false),
                    PolicyVersion = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    CapturedByMethod = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false),
                    EvidenceRef = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true),
                    ConsentStatus = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false),
                    RecordedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    GrantedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RevocationReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles_ConsentRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_profiles_ConsentRecords_identity_Users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profiles_ConsentRecords_profiles_GuardianContacts_GuardianCo~",
                        column: x => x.GuardianContactId,
                        principalTable: "profiles_GuardianContacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_profiles_ConsentRecords_profiles_StudentProfiles_StudentProf~",
                        column: x => x.StudentProfileId,
                        principalTable: "profiles_StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "classes_ClassBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClassOfferingId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BatchName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Capacity = table.Column<int>(type: "int", nullable: false, defaultValue: 20),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "varbinary(16)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classes_ClassBatches", x => x.Id);
                    table.CheckConstraint("CK_ClassBatches_Capacity", "`Capacity` BETWEEN 1 AND 20");
                    table.ForeignKey(
                        name: "FK_classes_ClassBatches_classes_ClassOfferings_ClassOfferingId",
                        column: x => x.ClassOfferingId,
                        principalTable: "classes_ClassOfferings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "classes_ClassSubjects",
                columns: table => new
                {
                    ClassOfferingId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubjectId = table.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classes_ClassSubjects", x => new { x.ClassOfferingId, x.SubjectId });
                    table.ForeignKey(
                        name: "FK_classes_ClassSubjects_catalog_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "catalog_Subjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_classes_ClassSubjects_classes_ClassOfferings_ClassOfferingId",
                        column: x => x.ClassOfferingId,
                        principalTable: "classes_ClassOfferings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "media_DemoVideos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClassOfferingId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    SecureStorageKey = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    ProviderAssetId = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    ContentType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    FileSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    DurationSeconds = table.Column<int>(type: "int", nullable: false),
                    ProcessingStatus = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ModerationStatus = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ReviewedByAdminId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RejectionReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RightsDeclared = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    RightsEvidence = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    UploadExpiresAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    UploadedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_media_DemoVideos", x => x.Id);
                    table.CheckConstraint("CK_DemoVideos_Duration", "`DurationSeconds` >= 0");
                    table.CheckConstraint("CK_DemoVideos_Size", "`FileSizeBytes` >= 0");
                    table.ForeignKey(
                        name: "FK_media_DemoVideos_classes_ClassOfferings_ClassOfferingId",
                        column: x => x.ClassOfferingId,
                        principalTable: "classes_ClassOfferings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_media_DemoVideos_identity_Users_ReviewedByAdminId",
                        column: x => x.ReviewedByAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_media_DemoVideos_profiles_TeacherProfiles_TeacherProfileId",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "xact_XactAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ExamId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    DeadlineAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Score = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    CorrectCount = table.Column<int>(type: "int", nullable: false),
                    IncorrectCount = table.Column<int>(type: "int", nullable: false),
                    UnansweredCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_xact_XactAttempts", x => x.Id);
                    table.CheckConstraint("CK_XactAttempts_Counts", "`CorrectCount` >= 0 AND `IncorrectCount` >= 0 AND `UnansweredCount` >= 0");
                    table.ForeignKey(
                        name: "FK_xact_XactAttempts_profiles_StudentProfiles_StudentId",
                        column: x => x.StudentId,
                        principalTable: "profiles_StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_xact_XactAttempts_xact_XactExams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "xact_XactExams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "xact_XactExamQuestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ExamId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ExternalQuestionSourceId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ExternalQuestionId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    PermittedSnapshotReference = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_xact_XactExamQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_xact_XactExamQuestions_xact_ExternalQuestionSources_External~",
                        column: x => x.ExternalQuestionSourceId,
                        principalTable: "xact_ExternalQuestionSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_xact_XactExamQuestions_xact_XactExams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "xact_XactExams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "classes_BatchSchedules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    BatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    DayOfWeek = table.Column<int>(type: "int", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    TimeZoneId = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, defaultValue: "Asia/Colombo"),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classes_BatchSchedules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_classes_BatchSchedules_classes_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "classes_ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "classes_TrialBookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    LiveSessionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classes_TrialBookings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_classes_TrialBookings_classes_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "classes_ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "commerce_Orders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PricingPolicyId = table.Column<Guid>(type: "char(36)", nullable: false),
                    HourlyRateSnapshot = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    BillableHoursSnapshot = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false, defaultValue: "LKR"),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commerce_Orders", x => x.Id);
                    table.CheckConstraint("CK_Orders_Amount", "`Amount` >= 0");
                    table.ForeignKey(
                        name: "FK_commerce_Orders_classes_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "classes_ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_commerce_Orders_commerce_PricingPolicies_PricingPolicyId",
                        column: x => x.PricingPolicyId,
                        principalTable: "commerce_PricingPolicies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_commerce_Orders_profiles_StudentProfiles_StudentId",
                        column: x => x.StudentId,
                        principalTable: "profiles_StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "live_LiveSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    BatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    ScheduledStartAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ScheduledEndAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ProviderName = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, defaultValue: "LiveKit"),
                    ProviderSessionId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ActualStartAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ActualEndAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CancelledAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CancellationReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    FlaggedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    FlagReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_live_LiveSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_live_LiveSessions_classes_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "classes_ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "resources_LearningMaterials",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClassOfferingId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BatchId = table.Column<Guid>(type: "char(36)", nullable: true),
                    UploadedByTeacherId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    OriginalFileName = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    FileSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    SecureStorageKey = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    WithdrawnAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resources_LearningMaterials", x => x.Id);
                    table.CheckConstraint("CK_LearningMaterials_Size", "`FileSizeBytes` >= 0");
                    table.ForeignKey(
                        name: "FK_resources_LearningMaterials_classes_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "classes_ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_resources_LearningMaterials_classes_ClassOfferings_ClassOffe~",
                        column: x => x.ClassOfferingId,
                        principalTable: "classes_ClassOfferings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_resources_LearningMaterials_profiles_TeacherProfiles_Uploade~",
                        column: x => x.UploadedByTeacherId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "xact_XactAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ExamId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BatchId = table.Column<Guid>(type: "char(36)", nullable: true),
                    AssignedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    DueAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_xact_XactAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_xact_XactAssignments_classes_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "classes_ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_xact_XactAssignments_profiles_TeacherProfiles_TeacherProfile~",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_xact_XactAssignments_xact_XactExams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "xact_XactExams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "xact_XactAttemptAnswers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    AttemptId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ExamQuestionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SelectedOption = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true),
                    SavedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    IsCorrect = table.Column<bool>(type: "tinyint(1)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_xact_XactAttemptAnswers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_xact_XactAttemptAnswers_xact_XactAttempts_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "xact_XactAttempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_xact_XactAttemptAnswers_xact_XactExamQuestions_ExamQuestionId",
                        column: x => x.ExamQuestionId,
                        principalTable: "xact_XactExamQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "classes_BatchSeatReservations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    OrderId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classes_BatchSeatReservations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_classes_BatchSeatReservations_classes_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "classes_ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_classes_BatchSeatReservations_commerce_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "commerce_Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_classes_BatchSeatReservations_profiles_StudentProfiles_Stude~",
                        column: x => x.StudentId,
                        principalTable: "profiles_StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "classes_Enrollments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    OrderId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    AccessStartsAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    AccessEndsAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    EnrolledAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    OnHoldAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    HoldReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_classes_Enrollments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_classes_Enrollments_classes_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "classes_ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_classes_Enrollments_commerce_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "commerce_Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_classes_Enrollments_profiles_StudentProfiles_StudentId",
                        column: x => x.StudentId,
                        principalTable: "profiles_StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "commerce_Payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    OrderId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ProviderName = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false, defaultValue: "PayHere"),
                    ProviderTransactionId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false, defaultValue: "LKR"),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    VerifiedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    FlaggedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    FlagReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    ReconciledAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ReconciledByAdminId = table.Column<Guid>(type: "char(36)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commerce_Payments", x => x.Id);
                    table.CheckConstraint("CK_Payments_Amount", "`Amount` >= 0");
                    table.ForeignKey(
                        name: "FK_commerce_Payments_commerce_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "commerce_Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "payouts_TeacherEarnings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherProfileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    OrderId = table.Column<Guid>(type: "char(36)", nullable: true),
                    EligibleCompletedHours = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    GrossAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CommissionAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    NetAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    CalculatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payouts_TeacherEarnings", x => x.Id);
                    table.CheckConstraint("CK_TeacherEarnings_Commission", "`CommissionAmount` >= 0");
                    table.CheckConstraint("CK_TeacherEarnings_Gross", "`GrossAmount` >= 0");
                    table.CheckConstraint("CK_TeacherEarnings_Net", "`NetAmount` >= 0");
                    table.ForeignKey(
                        name: "FK_payouts_TeacherEarnings_classes_ClassBatches_BatchId",
                        column: x => x.BatchId,
                        principalTable: "classes_ClassBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payouts_TeacherEarnings_commerce_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "commerce_Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_payouts_TeacherEarnings_profiles_TeacherProfiles_TeacherProf~",
                        column: x => x.TeacherProfileId,
                        principalTable: "profiles_TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "live_LiveAttendances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    LiveSessionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    JoinedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    LeftAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ProviderParticipantId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    DurationSeconds = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_live_LiveAttendances", x => x.Id);
                    table.CheckConstraint("CK_LiveAttendance_Duration", "`DurationSeconds` >= 0");
                    table.ForeignKey(
                        name: "FK_live_LiveAttendances_live_LiveSessions_LiveSessionId",
                        column: x => x.LiveSessionId,
                        principalTable: "live_LiveSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_live_LiveAttendances_profiles_StudentProfiles_StudentId",
                        column: x => x.StudentId,
                        principalTable: "profiles_StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "xact_XactAssignmentStudents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    AssignedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    AttemptId = table.Column<Guid>(type: "char(36)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_xact_XactAssignmentStudents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_xact_XactAssignmentStudents_profiles_StudentProfiles_Student~",
                        column: x => x.StudentId,
                        principalTable: "profiles_StudentProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_xact_XactAssignmentStudents_xact_XactAssignments_AssignmentId",
                        column: x => x.AssignmentId,
                        principalTable: "xact_XactAssignments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_xact_XactAssignmentStudents_xact_XactAttempts_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "xact_XactAttempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "commerce_PaymentEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    PaymentId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ProviderName = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ProviderEventId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    EventType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ProcessedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ProcessingStatus = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commerce_PaymentEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_commerce_PaymentEvents_commerce_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "commerce_Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "commerce_Refunds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    OrderId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PaymentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    RequestedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ReviewedByAdminId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ProcessedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ExternalReference = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    InformationRequest = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commerce_Refunds", x => x.Id);
                    table.CheckConstraint("CK_Refunds_Amount", "`Amount` > 0");
                    table.ForeignKey(
                        name: "FK_commerce_Refunds_commerce_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "commerce_Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_commerce_Refunds_commerce_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "commerce_Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_commerce_Refunds_identity_Users_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_commerce_Refunds_identity_Users_ReviewedByAdminId",
                        column: x => x.ReviewedByAdminId,
                        principalTable: "identity_Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.InsertData(
                table: "catalog_Streams",
                columns: new[] { "Id", "Code", "Description", "IsActive", "Name" },
                values: new object[,]
                {
                    { new Guid("44444444-4444-4444-4444-444444444444"), "BIO", "Biology, Chemistry, Physics", true, "Biological Science" },
                    { new Guid("55555555-5555-5555-5555-555555555555"), "MATHS", "Combined Mathematics, Chemistry, Physics", true, "Physical Science / Maths" }
                });

            migrationBuilder.InsertData(
                table: "catalog_Subjects",
                columns: new[] { "Id", "Code", "IsActive", "Name" },
                values: new object[,]
                {
                    { new Guid("66666666-6666-6666-6666-666666666661"), "BIO", true, "Biology" },
                    { new Guid("66666666-6666-6666-6666-666666666662"), "CHEM", true, "Chemistry" },
                    { new Guid("66666666-6666-6666-6666-666666666663"), "PHYS", true, "Physics" },
                    { new Guid("66666666-6666-6666-6666-666666666664"), "CMATH", true, "Combined Mathematics" }
                });

            migrationBuilder.InsertData(
                table: "identity_Roles",
                columns: new[] { "Id", "ConcurrencyStamp", "Description", "Name", "NormalizedName" },
                values: new object[,]
                {
                    { new Guid("11111111-1111-1111-1111-111111111111"), "4ecc58c2-3ab8-448a-80e4-fa63a600d51a", "Student account", "Student", "STUDENT" },
                    { new Guid("22222222-2222-2222-2222-222222222222"), "209da09a-1302-402e-b652-9d59adf0c214", "Teacher account", "Teacher", "TEACHER" },
                    { new Guid("33333333-3333-3333-3333-333333333333"), "48a21aa6-f49f-4139-8e53-1a3d5a949754", "Platform Administrator", "Admin", "ADMIN" },
                    { new Guid("99999999-9999-9999-9999-999999999999"), "f02f2e3f-4367-4166-8824-7000b786859e", "Teacher interview staff", "HR", "HR" }
                });

            migrationBuilder.InsertData(
                table: "catalog_StreamSubjects",
                columns: new[] { "StreamId", "SubjectId", "IsMandatory" },
                values: new object[,]
                {
                    { new Guid("44444444-4444-4444-4444-444444444444"), new Guid("66666666-6666-6666-6666-666666666661"), true },
                    { new Guid("44444444-4444-4444-4444-444444444444"), new Guid("66666666-6666-6666-6666-666666666662"), true },
                    { new Guid("44444444-4444-4444-4444-444444444444"), new Guid("66666666-6666-6666-6666-666666666663"), true },
                    { new Guid("55555555-5555-5555-5555-555555555555"), new Guid("66666666-6666-6666-6666-666666666662"), true },
                    { new Guid("55555555-5555-5555-5555-555555555555"), new Guid("66666666-6666-6666-6666-666666666663"), true },
                    { new Guid("55555555-5555-5555-5555-555555555555"), new Guid("66666666-6666-6666-6666-666666666664"), true }
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_AuditLogs_ActorUserId_CreatedAtUtc",
                table: "audit_AuditLogs",
                columns: new[] { "ActorUserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_audit_AuditLogs_CreatedAtUtc",
                table: "audit_AuditLogs",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_audit_AuditLogs_EntityType_EntityId",
                table: "audit_AuditLogs",
                columns: new[] { "EntityType", "EntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_catalog_Streams_Code",
                table: "catalog_Streams",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_catalog_StreamSubjects_SubjectId",
                table: "catalog_StreamSubjects",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_StudentSubjects_StudentProfileId_SubjectId",
                table: "catalog_StudentSubjects",
                columns: new[] { "StudentProfileId", "SubjectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_catalog_StudentSubjects_SubjectId",
                table: "catalog_StudentSubjects",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_Subjects_Code",
                table: "catalog_Subjects",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_catalog_SyllabusVersions_SubjectId",
                table: "catalog_SyllabusVersions",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_Topics_SyllabusVersionId",
                table: "catalog_Topics",
                column: "SyllabusVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_classes_BatchSchedules_BatchId_DayOfWeek",
                table: "classes_BatchSchedules",
                columns: new[] { "BatchId", "DayOfWeek" });

            migrationBuilder.CreateIndex(
                name: "IX_classes_BatchSeatReservations_BatchId_Status_ExpiresAtUtc",
                table: "classes_BatchSeatReservations",
                columns: new[] { "BatchId", "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_classes_BatchSeatReservations_OrderId",
                table: "classes_BatchSeatReservations",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_classes_BatchSeatReservations_StudentId",
                table: "classes_BatchSeatReservations",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_classes_ClassBatches_ClassOfferingId_Status",
                table: "classes_ClassBatches",
                columns: new[] { "ClassOfferingId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_classes_ClassOfferings_ClassCode",
                table: "classes_ClassOfferings",
                column: "ClassCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_classes_ClassOfferings_Status_Grade_Medium",
                table: "classes_ClassOfferings",
                columns: new[] { "Status", "Grade", "Medium" });

            migrationBuilder.CreateIndex(
                name: "IX_classes_ClassOfferings_TeacherProfileId",
                table: "classes_ClassOfferings",
                column: "TeacherProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_classes_ClassOfferings_TeacherProfileId_Status",
                table: "classes_ClassOfferings",
                columns: new[] { "TeacherProfileId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_classes_ClassSubjects_SubjectId_ClassOfferingId",
                table: "classes_ClassSubjects",
                columns: new[] { "SubjectId", "ClassOfferingId" });

            migrationBuilder.CreateIndex(
                name: "IX_classes_Enrollments_BatchId_StudentId_Status",
                table: "classes_Enrollments",
                columns: new[] { "BatchId", "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_classes_Enrollments_OrderId",
                table: "classes_Enrollments",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_classes_Enrollments_StudentId",
                table: "classes_Enrollments",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_classes_TrialBookings_BatchId",
                table: "classes_TrialBookings",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_classes_TrialBookings_LiveSessionId_StudentId",
                table: "classes_TrialBookings",
                columns: new[] { "LiveSessionId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_classes_TrialBookings_StudentId_Status",
                table: "classes_TrialBookings",
                columns: new[] { "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Orders_BatchId",
                table: "commerce_Orders",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Orders_PricingPolicyId",
                table: "commerce_Orders",
                column: "PricingPolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Orders_Status",
                table: "commerce_Orders",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Orders_StudentId_BatchId",
                table: "commerce_Orders",
                columns: new[] { "StudentId", "BatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_commerce_PaymentEvents_PaymentId",
                table: "commerce_PaymentEvents",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_PaymentEvents_ProcessingStatus",
                table: "commerce_PaymentEvents",
                column: "ProcessingStatus");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_PaymentEvents_ProviderName_ProviderEventId",
                table: "commerce_PaymentEvents",
                columns: new[] { "ProviderName", "ProviderEventId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Payments_OrderId",
                table: "commerce_Payments",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Payments_ProviderName_ProviderTransactionId",
                table: "commerce_Payments",
                columns: new[] { "ProviderName", "ProviderTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Payments_Status",
                table: "commerce_Payments",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_PricingPolicies_CreatedByAdminId",
                table: "commerce_PricingPolicies",
                column: "CreatedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_PricingPolicies_IsActive_EffectiveFromUtc",
                table: "commerce_PricingPolicies",
                columns: new[] { "IsActive", "EffectiveFromUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Refunds_OrderId",
                table: "commerce_Refunds",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Refunds_PaymentId",
                table: "commerce_Refunds",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Refunds_RequestedByUserId",
                table: "commerce_Refunds",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Refunds_ReviewedByAdminId",
                table: "commerce_Refunds",
                column: "ReviewedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_commerce_Refunds_Status",
                table: "commerce_Refunds",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_community_ForumComments_AuthorUserId",
                table: "community_ForumComments",
                column: "AuthorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_community_ForumComments_ForumPostId_Status",
                table: "community_ForumComments",
                columns: new[] { "ForumPostId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_community_ForumComments_ParentCommentId",
                table: "community_ForumComments",
                column: "ParentCommentId");

            migrationBuilder.CreateIndex(
                name: "IX_community_ForumPosts_AuthorUserId",
                table: "community_ForumPosts",
                column: "AuthorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_community_ForumPosts_SubjectId_Status_CreatedAtUtc",
                table: "community_ForumPosts",
                columns: new[] { "SubjectId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_community_ForumReports_ForumCommentId_Status",
                table: "community_ForumReports",
                columns: new[] { "ForumCommentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_community_ForumReports_ForumPostId_Status",
                table: "community_ForumReports",
                columns: new[] { "ForumPostId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_community_ForumReports_ReportedByUserId",
                table: "community_ForumReports",
                column: "ReportedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_community_ForumReports_ReviewedByAdminId",
                table: "community_ForumReports",
                column: "ReviewedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_identity_EmailVerificationOtps_ExpiresAtUtc",
                table: "identity_EmailVerificationOtps",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_identity_EmailVerificationOtps_UserId_Purpose_CreatedAtUtc",
                table: "identity_EmailVerificationOtps",
                columns: new[] { "UserId", "Purpose", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_identity_RoleClaims_RoleId",
                table: "identity_RoleClaims",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "RoleNameIndex",
                table: "identity_Roles",
                column: "NormalizedName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_identity_UserClaims_UserId",
                table: "identity_UserClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_identity_UserLogins_UserId",
                table: "identity_UserLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_identity_UserRoles_RoleId",
                table: "identity_UserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                table: "identity_Users",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                table: "identity_Users",
                column: "NormalizedUserName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_identity_UserSessions_RefreshTokenHash",
                table: "identity_UserSessions",
                column: "RefreshTokenHash");

            migrationBuilder.CreateIndex(
                name: "IX_identity_UserSessions_UserId",
                table: "identity_UserSessions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_live_LiveAttendances_LiveSessionId_StudentId",
                table: "live_LiveAttendances",
                columns: new[] { "LiveSessionId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_live_LiveAttendances_StudentId",
                table: "live_LiveAttendances",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_live_LiveSessions_BatchId_Status_ScheduledStartAtUtc",
                table: "live_LiveSessions",
                columns: new[] { "BatchId", "Status", "ScheduledStartAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_live_LiveSessions_ProviderSessionId",
                table: "live_LiveSessions",
                column: "ProviderSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_media_DemoVideos_ClassOfferingId_ModerationStatus",
                table: "media_DemoVideos",
                columns: new[] { "ClassOfferingId", "ModerationStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_media_DemoVideos_ReviewedByAdminId",
                table: "media_DemoVideos",
                column: "ReviewedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_media_DemoVideos_TeacherProfileId",
                table: "media_DemoVideos",
                column: "TeacherProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_notifications_Announcements_Status_PublishedAtUtc",
                table: "notifications_Announcements",
                columns: new[] { "Status", "PublishedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_notifications_Notifications_CreatedAtUtc",
                table: "notifications_Notifications",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_notifications_Notifications_UserId_IsRead_CreatedAtUtc",
                table: "notifications_Notifications",
                columns: new[] { "UserId", "IsRead", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_notifications_TutorMessages_TeacherProfileId_CreatedAtUtc",
                table: "notifications_TutorMessages",
                columns: new[] { "TeacherProfileId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_payouts_FinancialLedgerEntries_SourceType_SourceId",
                table: "payouts_FinancialLedgerEntries",
                columns: new[] { "SourceType", "SourceId" });

            migrationBuilder.CreateIndex(
                name: "IX_payouts_FinancialLedgerEntries_TransactionGroupId",
                table: "payouts_FinancialLedgerEntries",
                column: "TransactionGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_payouts_TeacherEarnings_BatchId",
                table: "payouts_TeacherEarnings",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_payouts_TeacherEarnings_OrderId",
                table: "payouts_TeacherEarnings",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_payouts_TeacherEarnings_Status",
                table: "payouts_TeacherEarnings",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_payouts_TeacherEarnings_TeacherProfileId_BatchId",
                table: "payouts_TeacherEarnings",
                columns: new[] { "TeacherProfileId", "BatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_payouts_TeacherPayouts_ApprovedByAdminId",
                table: "payouts_TeacherPayouts",
                column: "ApprovedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_payouts_TeacherPayouts_ProcessedByAdminId",
                table: "payouts_TeacherPayouts",
                column: "ProcessedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_payouts_TeacherPayouts_TeacherProfileId_Status",
                table: "payouts_TeacherPayouts",
                columns: new[] { "TeacherProfileId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_profiles_ConsentRecords_GuardianContactId_PurposeCode_Consen~",
                table: "profiles_ConsentRecords",
                columns: new[] { "GuardianContactId", "PurposeCode", "ConsentStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_profiles_ConsentRecords_RecordedByUserId",
                table: "profiles_ConsentRecords",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_ConsentRecords_StudentProfileId",
                table: "profiles_ConsentRecords",
                column: "StudentProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_GuardianContacts_StudentProfileId_RemovedAtUtc",
                table: "profiles_GuardianContacts",
                columns: new[] { "StudentProfileId", "RemovedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_profiles_StudentProfiles_StreamId",
                table: "profiles_StudentProfiles",
                column: "StreamId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_StudentProfiles_StudentCode",
                table: "profiles_StudentProfiles",
                column: "StudentCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_profiles_StudentProfiles_UserId",
                table: "profiles_StudentProfiles",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherApplicationReviews_ReviewedByAdminId",
                table: "profiles_TeacherApplicationReviews",
                column: "ReviewedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherApplicationReviews_TeacherProfileId_Reviewed~",
                table: "profiles_TeacherApplicationReviews",
                columns: new[] { "TeacherProfileId", "ReviewedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherApplicationSubjects_SubjectId",
                table: "profiles_TeacherApplicationSubjects",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherFinalReviews_ReviewedByAdminId",
                table: "profiles_TeacherFinalReviews",
                column: "ReviewedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherFinalReviews_TeacherProfileId_ReviewedAtUtc",
                table: "profiles_TeacherFinalReviews",
                columns: new[] { "TeacherProfileId", "ReviewedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherIdentityDocuments_TeacherProfileId",
                table: "profiles_TeacherIdentityDocuments",
                column: "TeacherProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherInterviews_ResultByHrId",
                table: "profiles_TeacherInterviews",
                column: "ResultByHrId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherInterviews_ScheduledByHrId",
                table: "profiles_TeacherInterviews",
                column: "ScheduledByHrId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherInterviews_TeacherProfileId_CreatedAtUtc",
                table: "profiles_TeacherInterviews",
                columns: new[] { "TeacherProfileId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherProfiles_NicNumber",
                table: "profiles_TeacherProfiles",
                column: "NicNumber");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherProfiles_TeacherCode",
                table: "profiles_TeacherProfiles",
                column: "TeacherCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherProfiles_UserId",
                table: "profiles_TeacherProfiles",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherProfiles_VerificationStatus_Id",
                table: "profiles_TeacherProfiles",
                columns: new[] { "VerificationStatus", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherProfiles_VerifiedByAdminId",
                table: "profiles_TeacherProfiles",
                column: "VerifiedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherVerificationReviews_ReviewedByAdminId",
                table: "profiles_TeacherVerificationReviews",
                column: "ReviewedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_TeacherVerificationReviews_TeacherProfileId",
                table: "profiles_TeacherVerificationReviews",
                column: "TeacherProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_resources_LearningMaterials_BatchId",
                table: "resources_LearningMaterials",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_resources_LearningMaterials_ClassOfferingId",
                table: "resources_LearningMaterials",
                column: "ClassOfferingId");

            migrationBuilder.CreateIndex(
                name: "IX_resources_LearningMaterials_UploadedByTeacherId",
                table: "resources_LearningMaterials",
                column: "UploadedByTeacherId");

            migrationBuilder.CreateIndex(
                name: "IX_safeguarding_SupportCaseActions_ActorUserId",
                table: "safeguarding_SupportCaseActions",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_safeguarding_SupportCaseActions_SupportCaseId",
                table: "safeguarding_SupportCaseActions",
                column: "SupportCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_safeguarding_SupportCases_AssignedAdminId",
                table: "safeguarding_SupportCases",
                column: "AssignedAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_safeguarding_SupportCases_ReporterUserId",
                table: "safeguarding_SupportCases",
                column: "ReporterUserId");

            migrationBuilder.CreateIndex(
                name: "IX_safeguarding_SupportCases_Status_Priority_CaseType",
                table: "safeguarding_SupportCases",
                columns: new[] { "Status", "Priority", "CaseType" });

            migrationBuilder.CreateIndex(
                name: "IX_xact_ExternalQuestionSources_ProviderCode",
                table: "xact_ExternalQuestionSources",
                column: "ProviderCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactAssignments_BatchId",
                table: "xact_XactAssignments",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactAssignments_ExamId",
                table: "xact_XactAssignments",
                column: "ExamId");

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactAssignments_TeacherProfileId_ExamId",
                table: "xact_XactAssignments",
                columns: new[] { "TeacherProfileId", "ExamId" });

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactAssignmentStudents_AssignmentId_StudentId",
                table: "xact_XactAssignmentStudents",
                columns: new[] { "AssignmentId", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactAssignmentStudents_AttemptId",
                table: "xact_XactAssignmentStudents",
                column: "AttemptId");

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactAssignmentStudents_StudentId",
                table: "xact_XactAssignmentStudents",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactAttemptAnswers_AttemptId_ExamQuestionId",
                table: "xact_XactAttemptAnswers",
                columns: new[] { "AttemptId", "ExamQuestionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactAttemptAnswers_ExamQuestionId",
                table: "xact_XactAttemptAnswers",
                column: "ExamQuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactAttempts_ExamId_StudentId_Status",
                table: "xact_XactAttempts",
                columns: new[] { "ExamId", "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactAttempts_StudentId",
                table: "xact_XactAttempts",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactExamQuestions_ExamId_ExternalQuestionSourceId_Exter~",
                table: "xact_XactExamQuestions",
                columns: new[] { "ExamId", "ExternalQuestionSourceId", "ExternalQuestionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactExamQuestions_ExamId_Position",
                table: "xact_XactExamQuestions",
                columns: new[] { "ExamId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactExamQuestions_ExternalQuestionSourceId",
                table: "xact_XactExamQuestions",
                column: "ExternalQuestionSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactExams_OwnerStudentId",
                table: "xact_XactExams",
                column: "OwnerStudentId");

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactExams_OwnerTeacherId",
                table: "xact_XactExams",
                column: "OwnerTeacherId");

            migrationBuilder.CreateIndex(
                name: "IX_xact_XactExams_SubjectId_Status",
                table: "xact_XactExams",
                columns: new[] { "SubjectId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_AuditLogs");

            migrationBuilder.DropTable(
                name: "catalog_StreamSubjects");

            migrationBuilder.DropTable(
                name: "catalog_StudentSubjects");

            migrationBuilder.DropTable(
                name: "catalog_Topics");

            migrationBuilder.DropTable(
                name: "classes_BatchSchedules");

            migrationBuilder.DropTable(
                name: "classes_BatchSeatReservations");

            migrationBuilder.DropTable(
                name: "classes_ClassSubjects");

            migrationBuilder.DropTable(
                name: "classes_Enrollments");

            migrationBuilder.DropTable(
                name: "classes_TrialBookings");

            migrationBuilder.DropTable(
                name: "commerce_PaymentEvents");

            migrationBuilder.DropTable(
                name: "commerce_Refunds");

            migrationBuilder.DropTable(
                name: "community_ForumReports");

            migrationBuilder.DropTable(
                name: "identity_EmailVerificationOtps");

            migrationBuilder.DropTable(
                name: "identity_RoleClaims");

            migrationBuilder.DropTable(
                name: "identity_UserClaims");

            migrationBuilder.DropTable(
                name: "identity_UserLogins");

            migrationBuilder.DropTable(
                name: "identity_UserRoles");

            migrationBuilder.DropTable(
                name: "identity_UserSessions");

            migrationBuilder.DropTable(
                name: "identity_UserTokens");

            migrationBuilder.DropTable(
                name: "live_LiveAttendances");

            migrationBuilder.DropTable(
                name: "media_DemoVideos");

            migrationBuilder.DropTable(
                name: "notifications_Announcements");

            migrationBuilder.DropTable(
                name: "notifications_Notifications");

            migrationBuilder.DropTable(
                name: "notifications_PlatformSettings");

            migrationBuilder.DropTable(
                name: "notifications_TutorMessages");

            migrationBuilder.DropTable(
                name: "payouts_FinancialLedgerEntries");

            migrationBuilder.DropTable(
                name: "payouts_TeacherEarnings");

            migrationBuilder.DropTable(
                name: "payouts_TeacherPayouts");

            migrationBuilder.DropTable(
                name: "profiles_ConsentRecords");

            migrationBuilder.DropTable(
                name: "profiles_TeacherApplicationReviews");

            migrationBuilder.DropTable(
                name: "profiles_TeacherApplicationSubjects");

            migrationBuilder.DropTable(
                name: "profiles_TeacherFinalReviews");

            migrationBuilder.DropTable(
                name: "profiles_TeacherIdentityDocuments");

            migrationBuilder.DropTable(
                name: "profiles_TeacherInterviews");

            migrationBuilder.DropTable(
                name: "profiles_TeacherVerificationReviews");

            migrationBuilder.DropTable(
                name: "resources_LearningMaterials");

            migrationBuilder.DropTable(
                name: "safeguarding_SupportCaseActions");

            migrationBuilder.DropTable(
                name: "xact_XactAssignmentStudents");

            migrationBuilder.DropTable(
                name: "xact_XactAttemptAnswers");

            migrationBuilder.DropTable(
                name: "catalog_SyllabusVersions");

            migrationBuilder.DropTable(
                name: "commerce_Payments");

            migrationBuilder.DropTable(
                name: "community_ForumComments");

            migrationBuilder.DropTable(
                name: "identity_Roles");

            migrationBuilder.DropTable(
                name: "live_LiveSessions");

            migrationBuilder.DropTable(
                name: "profiles_GuardianContacts");

            migrationBuilder.DropTable(
                name: "safeguarding_SupportCases");

            migrationBuilder.DropTable(
                name: "xact_XactAssignments");

            migrationBuilder.DropTable(
                name: "xact_XactAttempts");

            migrationBuilder.DropTable(
                name: "xact_XactExamQuestions");

            migrationBuilder.DropTable(
                name: "commerce_Orders");

            migrationBuilder.DropTable(
                name: "community_ForumPosts");

            migrationBuilder.DropTable(
                name: "xact_ExternalQuestionSources");

            migrationBuilder.DropTable(
                name: "xact_XactExams");

            migrationBuilder.DropTable(
                name: "classes_ClassBatches");

            migrationBuilder.DropTable(
                name: "commerce_PricingPolicies");

            migrationBuilder.DropTable(
                name: "catalog_Subjects");

            migrationBuilder.DropTable(
                name: "profiles_StudentProfiles");

            migrationBuilder.DropTable(
                name: "classes_ClassOfferings");

            migrationBuilder.DropTable(
                name: "catalog_Streams");

            migrationBuilder.DropTable(
                name: "profiles_TeacherProfiles");

            migrationBuilder.DropTable(
                name: "identity_Users");
        }
    }
}
