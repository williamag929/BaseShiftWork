using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:CollationDefinition:loqzen_ignore_case", "und-u-ks-level2,und-u-ks-level2,icu,False");

            migrationBuilder.CreateTable(
                name: "Accounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "loqzen_ignore_case"),
                    PreferredLanguage = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    MustResetPassword = table.Column<bool>(type: "boolean", nullable: false),
                    LockoutRound = table.Column<int>(type: "integer", nullable: false),
                    PendingCompany = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    LastCodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "loqzen_ignore_case"),
                    UserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, collation: "loqzen_ignore_case"),
                    NormalizedUserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, collation: "loqzen_ignore_case"),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, collation: "loqzen_ignore_case"),
                    NormalizedEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, collation: "loqzen_ignore_case"),
                    EmailConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    SecurityStamp = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    ConcurrencyStamp = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    PhoneNumber = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, collation: "loqzen_ignore_case"),
                    PhoneNumberConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Accounts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AuditHistories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    EntityName = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    EntityId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    ActionType = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    ActionDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    UserName = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    FieldName = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    OldValue = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    NewValue = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    ChangeDescription = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Metadata = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditHistories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ClockReminders",
                columns: table => new
                {
                    ClockReminderId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, collation: "loqzen_ignore_case"),
                    ShiftAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    SentAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Delivered = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClockReminders", x => x.ClockReminderId);
                });

            migrationBuilder.CreateTable(
                name: "Companies",
                columns: table => new
                {
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Address = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    PhoneNumber = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Email = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Website = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    ExternalCode = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    TimeZone = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Currency = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    LogoUrl = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Settings = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Plan = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    PlanExpiresAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    OnboardingStatus = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    StripeCustomerId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    StripeSubscriptionId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    TrialEndsAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    SubscriptionStatus = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    CurrentPeriodEnd = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Companies", x => x.CompanyId);
                });

            migrationBuilder.CreateTable(
                name: "Invitations",
                columns: table => new
                {
                    InvitationId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false, collation: "loqzen_ignore_case"),
                    RoleIds = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false, collation: "loqzen_ignore_case"),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "loqzen_ignore_case"),
                    InvitedBy = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    AcceptedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Invitations", x => x.InvitationId);
                });

            migrationBuilder.CreateTable(
                name: "KioskAnswers",
                columns: table => new
                {
                    KioskAnswerId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    ShiftEventId = table.Column<Guid>(type: "uuid", nullable: false),
                    KioskQuestionId = table.Column<int>(type: "integer", nullable: false),
                    AnswerText = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KioskAnswers", x => x.KioskAnswerId);
                });

            migrationBuilder.CreateTable(
                name: "KioskQuestions",
                columns: table => new
                {
                    KioskQuestionId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    QuestionText = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    QuestionType = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    OptionsJson = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    IsRequired = table.Column<bool>(type: "boolean", nullable: false),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KioskQuestions", x => x.KioskQuestionId);
                });

            migrationBuilder.CreateTable(
                name: "Permissions",
                columns: table => new
                {
                    PermissionId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Key = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Description = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Permissions", x => x.PermissionId);
                });

            migrationBuilder.CreateTable(
                name: "PunchCorrections",
                columns: table => new
                {
                    PunchCorrectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, collation: "loqzen_ignore_case"),
                    Before = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    After = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CorrectedByPersonId = table.Column<int>(type: "integer", nullable: true),
                    CorrectedByCompanyUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true, collation: "loqzen_ignore_case"),
                    CorrectedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "loqzen_ignore_case"),
                    CorrectedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PunchCorrections", x => x.PunchCorrectionId);
                });

            migrationBuilder.CreateTable(
                name: "ReplacementRequests",
                columns: table => new
                {
                    RequestId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    ShiftId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    InitiatedBy = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    AcceptedBy = table.Column<int>(type: "integer", nullable: true),
                    AcceptedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReplacementRequests", x => x.RequestId);
                });

            migrationBuilder.CreateTable(
                name: "ShiftSummaryApprovals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    Day = table.Column<DateTime>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, collation: "loqzen_ignore_case"),
                    ApprovedBy = table.Column<int>(type: "integer", nullable: true),
                    ApprovedByCompanyUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true, collation: "loqzen_ignore_case"),
                    ApprovedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ApprovedMinutes = table.Column<int>(type: "integer", nullable: true),
                    ApprovedFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "loqzen_ignore_case"),
                    Notes = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftSummaryApprovals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SignInEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false, collation: "loqzen_ignore_case"),
                    Result = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, collation: "loqzen_ignore_case"),
                    Device = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "loqzen_ignore_case"),
                    Address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "loqzen_ignore_case"),
                    At = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SignInEvents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StripeProcessedEvents",
                columns: table => new
                {
                    EventId = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false, collation: "loqzen_ignore_case"),
                    Type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "loqzen_ignore_case"),
                    ProcessedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StripeProcessedEvents", x => x.EventId);
                });

            migrationBuilder.CreateTable(
                name: "AccountAuthenticators",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LoginProvider = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "loqzen_ignore_case"),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "loqzen_ignore_case"),
                    Value = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountAuthenticators", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_AccountAuthenticators_Accounts_UserId",
                        column: x => x.UserId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AccountClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClaimType = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    ClaimValue = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AccountClaims_Accounts_UserId",
                        column: x => x.UserId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AccountLogins",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "loqzen_ignore_case"),
                    ProviderKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "loqzen_ignore_case"),
                    ProviderDisplayName = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_AccountLogins_Accounts_UserId",
                        column: x => x.UserId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AccountSessions",
                columns: table => new
                {
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Client = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "loqzen_ignore_case"),
                    Device = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "loqzen_ignore_case"),
                    Remember = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    LastUsedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountSessions", x => x.SessionId);
                    table.ForeignKey(
                        name: "FK_AccountSessions_Accounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AccountTokens",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Purpose = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "loqzen_ignore_case"),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "loqzen_ignore_case"),
                    Data = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Tries = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UsedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountTokens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AccountTokens_Accounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CompanySettings",
                columns: table => new
                {
                    SettingsId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    DefaultTimeZone = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    DefaultLanguage = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    FirstDayOfWeek = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    DateFormat = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    TimeFormat = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CurrencySymbol = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    MinimumHourlyRate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    RegularOvertimePercentage = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    NightShiftOvertimePercentage = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    HolidayOvertimePercentage = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    WeekendOvertimePercentage = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    NightShiftStartTime = table.Column<TimeSpan>(type: "interval", nullable: false),
                    NightShiftEndTime = table.Column<TimeSpan>(type: "interval", nullable: false),
                    DailyOvertimeThreshold = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    WeeklyOvertimeThreshold = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DefaultPtoAccrualRate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    MaximumPtoBalance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    PtoRolloverAllowed = table.Column<bool>(type: "boolean", nullable: false),
                    MaximumPtoRollover = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    SickLeaveAccrualRate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    SickLeaveMaximumBalance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    RequireManagerApprovalForPto = table.Column<bool>(type: "boolean", nullable: false),
                    MinimumNoticeDaysForPto = table.Column<int>(type: "integer", nullable: false),
                    AutoApproveShifts = table.Column<bool>(type: "boolean", nullable: false),
                    AllowEmployeeShiftSwaps = table.Column<bool>(type: "boolean", nullable: false),
                    RequireManagerApprovalForSwaps = table.Column<bool>(type: "boolean", nullable: false),
                    MaximumConsecutiveWorkDays = table.Column<int>(type: "integer", nullable: true),
                    MinimumHoursBetweenShifts = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    MaximumDailyHours = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    MaximumWeeklyHours = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    AllowOverlappingShifts = table.Column<bool>(type: "boolean", nullable: false),
                    GracePeriodLateClockIn = table.Column<int>(type: "integer", nullable: false),
                    AutoClockOutAfter = table.Column<int>(type: "integer", nullable: false),
                    RequireGeoLocationForClockIn = table.Column<bool>(type: "boolean", nullable: false),
                    GeoFenceRadius = table.Column<int>(type: "integer", nullable: false),
                    AllowEarlyClockIn = table.Column<int>(type: "integer", nullable: false),
                    RequireBreakClocks = table.Column<bool>(type: "boolean", nullable: false),
                    MinimumBreakDuration = table.Column<int>(type: "integer", nullable: false),
                    AutoDeductBreakMinutes = table.Column<int>(type: "integer", nullable: false, defaultValue: 30),
                    EmailNotificationsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    SmsNotificationsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    PushNotificationsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    NotifyOnShiftAssignment = table.Column<bool>(type: "boolean", nullable: false),
                    NotifyOnShiftChanges = table.Column<bool>(type: "boolean", nullable: false),
                    NotifyOnTimeOffApproval = table.Column<bool>(type: "boolean", nullable: false),
                    NotifyOnReplacementRequest = table.Column<bool>(type: "boolean", nullable: false),
                    ClockReminderMinutes = table.Column<int>(type: "integer", nullable: false, defaultValue: 10),
                    ReminderHoursBeforeShift = table.Column<int>(type: "integer", nullable: false),
                    FiscalYearStartMonth = table.Column<int>(type: "integer", nullable: false),
                    PayrollPeriod = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    PayPeriodStart = table.Column<DateOnly>(type: "date", nullable: true),
                    EmployeeIdPrefix = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    RequireTwoFactorAuth = table.Column<bool>(type: "boolean", nullable: false),
                    SessionTimeout = table.Column<int>(type: "integer", nullable: false),
                    PasswordExpirationDays = table.Column<int>(type: "integer", nullable: false),
                    MinimumPasswordLength = table.Column<int>(type: "integer", nullable: false),
                    KioskModeEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    KioskPinLength = table.Column<int>(type: "integer", nullable: false),
                    RequirePhotoOnClockIn = table.Column<bool>(type: "boolean", nullable: false),
                    ShowEmployeePhotosOnKiosk = table.Column<bool>(type: "boolean", nullable: false),
                    KioskTimeout = table.Column<int>(type: "integer", nullable: false),
                    AllowQuestionResponsesOnClockIn = table.Column<bool>(type: "boolean", nullable: false),
                    KioskAdminPasswordHash = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    LastUpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastUpdatedBy = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanySettings", x => x.SettingsId);
                    table.ForeignKey(
                        name: "FK_CompanySettings_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CompanyUsers",
                columns: table => new
                {
                    CompanyUserId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Uid = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Email = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    DisplayName = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    PhotoURL = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    EmailVerified = table.Column<bool>(type: "boolean", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    Theme = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyUsers", x => x.CompanyUserId);
                    table.ForeignKey(
                        name: "FK_CompanyUsers_Accounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CompanyUsers_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Crews",
                columns: table => new
                {
                    CrewId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Crews", x => x.CrewId);
                    table.ForeignKey(
                        name: "FK_Crews_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Locations",
                columns: table => new
                {
                    LocationId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Address = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    City = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    State = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Region = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Street = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Building = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Floor = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Department = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Country = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    ZipCode = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    GeoCoordinates = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    RatioMax = table.Column<int>(type: "integer", nullable: false),
                    PhoneNumber = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Email = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    ExternalCode = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    TimeZone = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Settings = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    IsSandbox = table.Column<bool>(type: "boolean", nullable: false),
                    RequirePin = table.Column<bool>(type: "boolean", nullable: false),
                    RequirePhoto = table.Column<bool>(type: "boolean", nullable: false),
                    RequireNfc = table.Column<bool>(type: "boolean", nullable: false),
                    NfcTagKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "loqzen_ignore_case"),
                    NfcLastTappedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Locations", x => x.LocationId);
                    table.ForeignKey(
                        name: "FK_Locations_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProcoreConnections",
                columns: table => new
                {
                    ProcoreConnectionId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    ProcoreCompanyId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    ClientId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    ClientSecret = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    BaseUrl = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    TokenUrl = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    AccessToken = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    TokenExpiresAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    AutoPushOnSubmit = table.Column<bool>(type: "boolean", nullable: false),
                    TimesheetSyncEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    LastSyncAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastSyncStatus = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcoreConnections", x => x.ProcoreConnectionId);
                    table.ForeignKey(
                        name: "FK_ProcoreConnections_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Roles",
                columns: table => new
                {
                    RoleId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Description = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Permissions = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.RoleId);
                    table.ForeignKey(
                        name: "FK_Roles_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TaskShifts",
                columns: table => new
                {
                    TaskShiftId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Title = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Description = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: true),
                    AreaId = table.Column<int>(type: "integer", nullable: true),
                    CreatedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastUpdatedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    LastUpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskShifts", x => x.TaskShiftId);
                    table.ForeignKey(
                        name: "FK_TaskShifts_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AccountSessionTokens",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "loqzen_ignore_case"),
                    ParentId = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UsedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountSessionTokens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AccountSessionTokens_AccountSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "AccountSessions",
                        principalColumn: "SessionId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Areas",
                columns: table => new
                {
                    AreaId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: false),
                    CostCodeId = table.Column<int>(type: "integer", nullable: true),
                    IsSandbox = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Areas", x => x.AreaId);
                    table.ForeignKey(
                        name: "FK_Areas_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "LocationId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CostCodes",
                columns: table => new
                {
                    CostCodeId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Code = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Description = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: true),
                    ExternalCode = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    IsSandbox = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CostCodes", x => x.CostCodeId);
                    table.ForeignKey(
                        name: "FK_CostCodes_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CostCodes_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "LocationId");
                });

            migrationBuilder.CreateTable(
                name: "LocationDailyReports",
                columns: table => new
                {
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: false),
                    ReportDate = table.Column<DateOnly>(type: "date", nullable: false),
                    WeatherDataJson = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Notes = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    TotalEmployees = table.Column<int>(type: "integer", nullable: false),
                    TotalHours = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    SubmittedByPersonId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocationDailyReports", x => x.ReportId);
                    table.ForeignKey(
                        name: "FK_LocationDailyReports_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "LocationId");
                });

            migrationBuilder.CreateTable(
                name: "People",
                columns: table => new
                {
                    PersonId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Email = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    PhoneNumber = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Address = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Pin = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    City = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    State = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Region = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Street = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Building = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Floor = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    StatusShiftWork = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    PhotoUrl = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    ExternalCode = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    LastUpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastUpdatedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    RoleId = table.Column<int>(type: "integer", nullable: true),
                    PtoAccrualRatePerMonth = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    PtoStartingBalance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    PtoStartDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    PtoLastAccruedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    IsSandbox = table.Column<bool>(type: "boolean", nullable: false),
                    PhotoExempt = table.Column<bool>(type: "boolean", nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    PreferredLanguage = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_People", x => x.PersonId);
                    table.ForeignKey(
                        name: "FK_People_Accounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_People_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_People_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "RoleId");
                });

            migrationBuilder.CreateTable(
                name: "RolePermissions",
                columns: table => new
                {
                    RoleId = table.Column<int>(type: "integer", nullable: false),
                    PermissionId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RolePermissions", x => new { x.RoleId, x.PermissionId });
                    table.ForeignKey(
                        name: "FK_RolePermissions_Permissions_PermissionId",
                        column: x => x.PermissionId,
                        principalTable: "Permissions",
                        principalColumn: "PermissionId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RolePermissions_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "RoleId");
                });

            migrationBuilder.CreateTable(
                name: "UserRoles",
                columns: table => new
                {
                    CompanyUserId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    RoleId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserRoles", x => new { x.CompanyUserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_UserRoles_CompanyUsers_CompanyUserId",
                        column: x => x.CompanyUserId,
                        principalTable: "CompanyUsers",
                        principalColumn: "CompanyUserId");
                    table.ForeignKey(
                        name: "FK_UserRoles_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "RoleId");
                });

            migrationBuilder.CreateTable(
                name: "Schedules",
                columns: table => new
                {
                    ScheduleId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CrewId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    TaskShiftId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: true),
                    AreaId = table.Column<int>(type: "integer", nullable: true),
                    StartDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    EndDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Settings = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    CreatedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ExternalCode = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    TimeZone = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Color = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Type = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    VoidedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    VoidedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Schedules", x => x.ScheduleId);
                    table.ForeignKey(
                        name: "FK_Schedules_Areas_AreaId",
                        column: x => x.AreaId,
                        principalTable: "Areas",
                        principalColumn: "AreaId");
                    table.ForeignKey(
                        name: "FK_Schedules_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId");
                    table.ForeignKey(
                        name: "FK_Schedules_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "LocationId");
                });

            migrationBuilder.CreateTable(
                name: "Bulletins",
                columns: table => new
                {
                    BulletinId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: true),
                    Title = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Content = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Type = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Priority = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    AttachmentUrls = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    PublishedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    CreatedByPersonId = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bulletins", x => x.BulletinId);
                    table.ForeignKey(
                        name: "FK_Bulletins_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "LocationId");
                    table.ForeignKey(
                        name: "FK_Bulletins_People_CreatedByPersonId",
                        column: x => x.CreatedByPersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "CompanyUserProfiles",
                columns: table => new
                {
                    ProfileId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyUserId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    RoleId = table.Column<int>(type: "integer", nullable: false),
                    PersonId = table.Column<int>(type: "integer", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    AssignedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    AssignedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    LastUpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastUpdatedBy = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyUserProfiles", x => x.ProfileId);
                    table.ForeignKey(
                        name: "FK_CompanyUserProfiles_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId");
                    table.ForeignKey(
                        name: "FK_CompanyUserProfiles_CompanyUsers_CompanyUserId",
                        column: x => x.CompanyUserId,
                        principalTable: "CompanyUsers",
                        principalColumn: "CompanyUserId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CompanyUserProfiles_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                    table.ForeignKey(
                        name: "FK_CompanyUserProfiles_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "RoleId");
                });

            migrationBuilder.CreateTable(
                name: "Credentials",
                columns: table => new
                {
                    CredentialId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Type = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    IssuingAuthority = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    CredentialNumber = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    IssueDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ExpiryDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DocumentUrl = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CreatedByPersonId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Credentials", x => x.CredentialId);
                    table.ForeignKey(
                        name: "FK_Credentials_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "device_tokens",
                columns: table => new
                {
                    device_token_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    company_id = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    person_id = table.Column<int>(type: "integer", nullable: false),
                    token = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, collation: "loqzen_ignore_case"),
                    platform = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "loqzen_ignore_case"),
                    device_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "loqzen_ignore_case"),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    last_updated = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_device_tokens", x => x.device_token_id);
                    table.ForeignKey(
                        name: "FK_device_tokens_Companies_company_id",
                        column: x => x.company_id,
                        principalTable: "Companies",
                        principalColumn: "CompanyId");
                    table.ForeignKey(
                        name: "FK_device_tokens_People_person_id",
                        column: x => x.person_id,
                        principalTable: "People",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "Documents",
                columns: table => new
                {
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: true),
                    Title = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Description = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Type = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    FileUrl = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    MimeType = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Version = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Tags = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    AccessLevel = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    AllowedRoleIds = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    UploadedByPersonId = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Documents", x => x.DocumentId);
                    table.ForeignKey(
                        name: "FK_Documents_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "LocationId");
                    table.ForeignKey(
                        name: "FK_Documents_People_UploadedByPersonId",
                        column: x => x.UploadedByPersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "PersonCrews",
                columns: table => new
                {
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    CrewId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonCrews", x => new { x.PersonId, x.CrewId });
                    table.ForeignKey(
                        name: "FK_PersonCrews_Crews_CrewId",
                        column: x => x.CrewId,
                        principalTable: "Crews",
                        principalColumn: "CrewId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PersonCrews_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "PTOLedger",
                columns: table => new
                {
                    PTOLedgerId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    EntryDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    HoursChange = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    BalanceAfter = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PTOLedger", x => x.PTOLedgerId);
                    table.ForeignKey(
                        name: "FK_PTOLedger_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "ReportMedia",
                columns: table => new
                {
                    MediaId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    ShiftEventId = table.Column<Guid>(type: "uuid", nullable: true),
                    MediaType = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    MediaUrl = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Caption = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    UploadedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportMedia", x => x.MediaId);
                    table.ForeignKey(
                        name: "FK_ReportMedia_LocationDailyReports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "LocationDailyReports",
                        principalColumn: "ReportId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ReportMedia_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "SafetyContents",
                columns: table => new
                {
                    SafetyContentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: true),
                    Title = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Description = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    Type = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    ContentUrl = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    TextContent = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    ThumbnailUrl = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    DurationMinutes = table.Column<int>(type: "integer", nullable: true),
                    IsAcknowledgmentRequired = table.Column<bool>(type: "boolean", nullable: false),
                    ScheduledFor = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    NotificationSent = table.Column<bool>(type: "boolean", nullable: false),
                    Tags = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    CreatedByPersonId = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SafetyContents", x => x.SafetyContentId);
                    table.ForeignKey(
                        name: "FK_SafetyContents_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "LocationId");
                    table.ForeignKey(
                        name: "FK_SafetyContents_People_CreatedByPersonId",
                        column: x => x.CreatedByPersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "ShiftEvents",
                columns: table => new
                {
                    EventLogId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    EventType = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    EventObject = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Description = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    CreatedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    KioskDevice = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    GeoLocation = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    PhotoUrl = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: true),
                    GeofenceStatus = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    GeofenceDistanceMeters = table.Column<double>(type: "double precision", nullable: true),
                    GeofenceReviewedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    GeofenceReviewedByPersonId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftEvents", x => x.EventLogId);
                    table.ForeignKey(
                        name: "FK_ShiftEvents_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId");
                    table.ForeignKey(
                        name: "FK_ShiftEvents_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "LocationId");
                    table.ForeignKey(
                        name: "FK_ShiftEvents_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TimeOffRequests",
                columns: table => new
                {
                    TimeOffRequestId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    Type = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    StartDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    EndDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    IsPartialDay = table.Column<bool>(type: "boolean", nullable: false),
                    PartialStartTime = table.Column<TimeSpan>(type: "interval", nullable: true),
                    PartialEndTime = table.Column<TimeSpan>(type: "interval", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ApprovedBy = table.Column<int>(type: "integer", nullable: true),
                    ApprovedByCompanyUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true, collation: "loqzen_ignore_case"),
                    ApprovedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    ApprovalNotes = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    HoursRequested = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    PtoBalanceBefore = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    PtoBalanceAfter = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimeOffRequests", x => x.TimeOffRequestId);
                    table.ForeignKey(
                        name: "FK_TimeOffRequests_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId");
                    table.ForeignKey(
                        name: "FK_TimeOffRequests_People_ApprovedBy",
                        column: x => x.ApprovedBy,
                        principalTable: "People",
                        principalColumn: "PersonId");
                    table.ForeignKey(
                        name: "FK_TimeOffRequests_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "ScheduleShifts",
                columns: table => new
                {
                    ScheduleShiftId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    ScheduleId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: false),
                    AreaId = table.Column<int>(type: "integer", nullable: false),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    TaskShiftId = table.Column<int>(type: "integer", nullable: true),
                    StartDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    EndDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    BreakDuration = table.Column<int>(type: "integer", nullable: true),
                    GeoLocation = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Notes = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Status = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CreatedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastUpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastUpdatedBy = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduleShifts", x => x.ScheduleShiftId);
                    table.ForeignKey(
                        name: "FK_ScheduleShifts_Areas_AreaId",
                        column: x => x.AreaId,
                        principalTable: "Areas",
                        principalColumn: "AreaId");
                    table.ForeignKey(
                        name: "FK_ScheduleShifts_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ScheduleShifts_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "LocationId");
                    table.ForeignKey(
                        name: "FK_ScheduleShifts_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                    table.ForeignKey(
                        name: "FK_ScheduleShifts_Schedules_ScheduleId",
                        column: x => x.ScheduleId,
                        principalTable: "Schedules",
                        principalColumn: "ScheduleId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ScheduleShifts_TaskShifts_TaskShiftId",
                        column: x => x.TaskShiftId,
                        principalTable: "TaskShifts",
                        principalColumn: "TaskShiftId");
                });

            migrationBuilder.CreateTable(
                name: "BulletinReads",
                columns: table => new
                {
                    BulletinReadId = table.Column<Guid>(type: "uuid", nullable: false),
                    BulletinId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BulletinReads", x => x.BulletinReadId);
                    table.ForeignKey(
                        name: "FK_BulletinReads_Bulletins_BulletinId",
                        column: x => x.BulletinId,
                        principalTable: "Bulletins",
                        principalColumn: "BulletinId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BulletinReads_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "DocumentReadLogs",
                columns: table => new
                {
                    LogId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentReadLogs", x => x.LogId);
                    table.ForeignKey(
                        name: "FK_DocumentReadLogs_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "DocumentId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DocumentReadLogs_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "SafetyAcknowledgments",
                columns: table => new
                {
                    AcknowledgmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    SafetyContentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    AcknowledgedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Notes = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SafetyAcknowledgments", x => x.AcknowledgmentId);
                    table.ForeignKey(
                        name: "FK_SafetyAcknowledgments_People_PersonId",
                        column: x => x.PersonId,
                        principalTable: "People",
                        principalColumn: "PersonId");
                    table.ForeignKey(
                        name: "FK_SafetyAcknowledgments_SafetyContents_SafetyContentId",
                        column: x => x.SafetyContentId,
                        principalTable: "SafetyContents",
                        principalColumn: "SafetyContentId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccountClaims_UserId",
                table: "AccountClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountLogins_UserId",
                table: "AccountLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                table: "Accounts",
                column: "NormalizedEmail",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                table: "Accounts",
                column: "NormalizedUserName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountSessions_AccountId",
                table: "AccountSessions",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountSessionTokens_Hash",
                table: "AccountSessionTokens",
                column: "Hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountSessionTokens_ParentId",
                table: "AccountSessionTokens",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountSessionTokens_SessionId",
                table: "AccountSessionTokens",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountTokens_AccountId",
                table: "AccountTokens",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountTokens_Hash",
                table: "AccountTokens",
                column: "Hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Areas_LocationId",
                table: "Areas",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditHistories_CompanyId_ActionDate",
                table: "AuditHistories",
                columns: new[] { "CompanyId", "ActionDate" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditHistories_CompanyId_EntityName_EntityId_ActionDate",
                table: "AuditHistories",
                columns: new[] { "CompanyId", "EntityName", "EntityId", "ActionDate" });

            migrationBuilder.CreateIndex(
                name: "IX_BulletinReads_BulletinId_PersonId",
                table: "BulletinReads",
                columns: new[] { "BulletinId", "PersonId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BulletinReads_PersonId",
                table: "BulletinReads",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_Bulletins_CompanyId_Status",
                table: "Bulletins",
                columns: new[] { "CompanyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Bulletins_CreatedByPersonId",
                table: "Bulletins",
                column: "CreatedByPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_Bulletins_LocationId",
                table: "Bulletins",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_ClockReminders_CompanyId_PersonId_Kind_ShiftAt",
                table: "ClockReminders",
                columns: new[] { "CompanyId", "PersonId", "Kind", "ShiftAt" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Companies_StripeCustomerId",
                table: "Companies",
                column: "StripeCustomerId",
                unique: true,
                filter: "\"StripeCustomerId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CompanySettings_CompanyId",
                table: "CompanySettings",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_CompanyUserProfiles_CompanyId_CompanyUserId_RoleId",
                table: "CompanyUserProfiles",
                columns: new[] { "CompanyId", "CompanyUserId", "RoleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CompanyUserProfiles_CompanyId_PersonId",
                table: "CompanyUserProfiles",
                columns: new[] { "CompanyId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_CompanyUserProfiles_CompanyUserId",
                table: "CompanyUserProfiles",
                column: "CompanyUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CompanyUserProfiles_PersonId",
                table: "CompanyUserProfiles",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_CompanyUserProfiles_RoleId",
                table: "CompanyUserProfiles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_CompanyUsers_AccountId",
                table: "CompanyUsers",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_CompanyUsers_CompanyId",
                table: "CompanyUsers",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_CompanyUsers_CompanyId_AccountId",
                table: "CompanyUsers",
                columns: new[] { "CompanyId", "AccountId" },
                unique: true,
                filter: "\"AccountId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CostCodes_CompanyId",
                table: "CostCodes",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_CostCodes_LocationId",
                table: "CostCodes",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_Credentials_PersonId",
                table: "Credentials",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_Crews_CompanyId",
                table: "Crews",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_device_tokens_company_id",
                table: "device_tokens",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "IX_device_tokens_person_id",
                table: "device_tokens",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentReadLogs_DocumentId",
                table: "DocumentReadLogs",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentReadLogs_PersonId",
                table: "DocumentReadLogs",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_Documents_CompanyId_Status_Type",
                table: "Documents",
                columns: new[] { "CompanyId", "Status", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_Documents_LocationId",
                table: "Documents",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_Documents_UploadedByPersonId",
                table: "Documents",
                column: "UploadedByPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_Invitations_CompanyId_PersonId",
                table: "Invitations",
                columns: new[] { "CompanyId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_Invitations_Hash",
                table: "Invitations",
                column: "Hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LocationDailyReports_CompanyId_LocationId_ReportDate",
                table: "LocationDailyReports",
                columns: new[] { "CompanyId", "LocationId", "ReportDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LocationDailyReports_LocationId",
                table: "LocationDailyReports",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_Locations_CompanyId",
                table: "Locations",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_Locations_NfcTagKey",
                table: "Locations",
                column: "NfcTagKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_People_AccountId",
                table: "People",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_People_CompanyId",
                table: "People",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_People_CompanyId_AccountId",
                table: "People",
                columns: new[] { "CompanyId", "AccountId" },
                unique: true,
                filter: "\"AccountId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_People_RoleId",
                table: "People",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_PersonCrews_CrewId",
                table: "PersonCrews",
                column: "CrewId");

            migrationBuilder.CreateIndex(
                name: "IX_ProcoreConnections_CompanyId",
                table: "ProcoreConnections",
                column: "CompanyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PTOLedger_PersonId",
                table: "PTOLedger",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_PunchCorrections_CompanyId_Day_PersonId",
                table: "PunchCorrections",
                columns: new[] { "CompanyId", "Day", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReportMedia_PersonId",
                table: "ReportMedia",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_ReportMedia_ReportId",
                table: "ReportMedia",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "IX_RolePermissions_PermissionId",
                table: "RolePermissions",
                column: "PermissionId");

            migrationBuilder.CreateIndex(
                name: "IX_Roles_CompanyId",
                table: "Roles",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_SafetyAcknowledgments_PersonId",
                table: "SafetyAcknowledgments",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_SafetyAcknowledgments_SafetyContentId_PersonId",
                table: "SafetyAcknowledgments",
                columns: new[] { "SafetyContentId", "PersonId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SafetyContents_CompanyId_Status_ScheduledFor",
                table: "SafetyContents",
                columns: new[] { "CompanyId", "Status", "ScheduledFor" });

            migrationBuilder.CreateIndex(
                name: "IX_SafetyContents_CreatedByPersonId",
                table: "SafetyContents",
                column: "CreatedByPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_SafetyContents_LocationId",
                table: "SafetyContents",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_Schedules_AreaId",
                table: "Schedules",
                column: "AreaId");

            migrationBuilder.CreateIndex(
                name: "IX_Schedules_CompanyId",
                table: "Schedules",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_Schedules_LocationId",
                table: "Schedules",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleShifts_AreaId",
                table: "ScheduleShifts",
                column: "AreaId");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleShifts_CompanyId_StartDate",
                table: "ScheduleShifts",
                columns: new[] { "CompanyId", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleShifts_LocationId",
                table: "ScheduleShifts",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleShifts_PersonId",
                table: "ScheduleShifts",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleShifts_ScheduleId",
                table: "ScheduleShifts",
                column: "ScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleShifts_TaskShiftId",
                table: "ScheduleShifts",
                column: "TaskShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftEvents_CompanyId_EventDate",
                table: "ShiftEvents",
                columns: new[] { "CompanyId", "EventDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftEvents_LocationId",
                table: "ShiftEvents",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftEvents_PersonId",
                table: "ShiftEvents",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSummaryApprovals_CompanyId_PersonId_Day",
                table: "ShiftSummaryApprovals",
                columns: new[] { "CompanyId", "PersonId", "Day" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SignInEvents_AccountId",
                table: "SignInEvents",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_SignInEvents_At",
                table: "SignInEvents",
                column: "At");

            migrationBuilder.CreateIndex(
                name: "IX_TaskShifts_CompanyId",
                table: "TaskShifts",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_TimeOffRequests_ApprovedBy",
                table: "TimeOffRequests",
                column: "ApprovedBy");

            migrationBuilder.CreateIndex(
                name: "IX_TimeOffRequests_CompanyId",
                table: "TimeOffRequests",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_TimeOffRequests_PersonId",
                table: "TimeOffRequests",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_CompanyId_CompanyUserId",
                table: "UserRoles",
                columns: new[] { "CompanyId", "CompanyUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_RoleId",
                table: "UserRoles",
                column: "RoleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountAuthenticators");

            migrationBuilder.DropTable(
                name: "AccountClaims");

            migrationBuilder.DropTable(
                name: "AccountLogins");

            migrationBuilder.DropTable(
                name: "AccountSessionTokens");

            migrationBuilder.DropTable(
                name: "AccountTokens");

            migrationBuilder.DropTable(
                name: "AuditHistories");

            migrationBuilder.DropTable(
                name: "BulletinReads");

            migrationBuilder.DropTable(
                name: "ClockReminders");

            migrationBuilder.DropTable(
                name: "CompanySettings");

            migrationBuilder.DropTable(
                name: "CompanyUserProfiles");

            migrationBuilder.DropTable(
                name: "CostCodes");

            migrationBuilder.DropTable(
                name: "Credentials");

            migrationBuilder.DropTable(
                name: "device_tokens");

            migrationBuilder.DropTable(
                name: "DocumentReadLogs");

            migrationBuilder.DropTable(
                name: "Invitations");

            migrationBuilder.DropTable(
                name: "KioskAnswers");

            migrationBuilder.DropTable(
                name: "KioskQuestions");

            migrationBuilder.DropTable(
                name: "PersonCrews");

            migrationBuilder.DropTable(
                name: "ProcoreConnections");

            migrationBuilder.DropTable(
                name: "PTOLedger");

            migrationBuilder.DropTable(
                name: "PunchCorrections");

            migrationBuilder.DropTable(
                name: "ReplacementRequests");

            migrationBuilder.DropTable(
                name: "ReportMedia");

            migrationBuilder.DropTable(
                name: "RolePermissions");

            migrationBuilder.DropTable(
                name: "SafetyAcknowledgments");

            migrationBuilder.DropTable(
                name: "ScheduleShifts");

            migrationBuilder.DropTable(
                name: "ShiftEvents");

            migrationBuilder.DropTable(
                name: "ShiftSummaryApprovals");

            migrationBuilder.DropTable(
                name: "SignInEvents");

            migrationBuilder.DropTable(
                name: "StripeProcessedEvents");

            migrationBuilder.DropTable(
                name: "TimeOffRequests");

            migrationBuilder.DropTable(
                name: "UserRoles");

            migrationBuilder.DropTable(
                name: "AccountSessions");

            migrationBuilder.DropTable(
                name: "Bulletins");

            migrationBuilder.DropTable(
                name: "Documents");

            migrationBuilder.DropTable(
                name: "Crews");

            migrationBuilder.DropTable(
                name: "LocationDailyReports");

            migrationBuilder.DropTable(
                name: "Permissions");

            migrationBuilder.DropTable(
                name: "SafetyContents");

            migrationBuilder.DropTable(
                name: "Schedules");

            migrationBuilder.DropTable(
                name: "TaskShifts");

            migrationBuilder.DropTable(
                name: "CompanyUsers");

            migrationBuilder.DropTable(
                name: "People");

            migrationBuilder.DropTable(
                name: "Areas");

            migrationBuilder.DropTable(
                name: "Accounts");

            migrationBuilder.DropTable(
                name: "Roles");

            migrationBuilder.DropTable(
                name: "Locations");

            migrationBuilder.DropTable(
                name: "Companies");
        }
    }
}
