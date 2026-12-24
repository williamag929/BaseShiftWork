using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class StoreRequirements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ClosedAt",
                table: "Companies",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ErasedAt",
                table: "Persons",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PendingDepartureNotices",
                columns: table => new
                {
                    PendingDepartureNoticeId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Name = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PendingDepartureNotices", x => x.PendingDepartureNoticeId);
                });

            migrationBuilder.CreateTable(
                name: "ErrorReports",
                columns: table => new
                {
                    ErrorReportId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    App = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, collation: "loqzen_ignore_case"),
                    AppVersion = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, collation: "loqzen_ignore_case"),
                    CompanyId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true, collation: "loqzen_ignore_case"),
                    Count = table.Column<int>(type: "integer", nullable: false),
                    DeviceModel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "loqzen_ignore_case"),
                    Fatal = table.Column<bool>(type: "boolean", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "loqzen_ignore_case"),
                    FirstSeen = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    LastSeen = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, collation: "loqzen_ignore_case"),
                    OsVersion = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true, collation: "loqzen_ignore_case"),
                    Platform = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "loqzen_ignore_case"),
                    Screen = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "loqzen_ignore_case"),
                    Stack = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ErrorReports", x => x.ErrorReportId);
                });

            migrationBuilder.CreateTable(
                name: "PendingFileDeletions",
                columns: table => new
                {
                    PendingFileDeletionId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Bucket = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Key = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false, collation: "loqzen_ignore_case"),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PendingFileDeletions", x => x.PendingFileDeletionId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ErrorReports_Fingerprint_AppVersion",
                table: "ErrorReports",
                columns: new[] { "Fingerprint", "AppVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ErrorReports_FirstSeen",
                table: "ErrorReports",
                column: "FirstSeen");

            migrationBuilder.CreateIndex(
                name: "IX_ErrorReports_LastSeen",
                table: "ErrorReports",
                column: "LastSeen");

            migrationBuilder.CreateIndex(
                name: "IX_PendingFileDeletions_NextAttemptAt",
                table: "PendingFileDeletions",
                column: "NextAttemptAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "ErrorReports");
            migrationBuilder.DropTable(name: "PendingDepartureNotices");
            migrationBuilder.DropColumn(name: "ErasedAt", table: "Persons");
            migrationBuilder.DropTable(name: "PendingFileDeletions");
            migrationBuilder.DropColumn(name: "ClosedAt", table: "Companies");
        }
    }
}
