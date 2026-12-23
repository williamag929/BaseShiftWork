using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class KioskPinProof : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PinChangedAt",
                table: "People",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RequirePinSince",
                table: "Locations",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "KioskPinKeys",
                columns: table => new
                {
                    CompanyId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false, collation: "loqzen_ignore_case"),
                    PublicKey = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    PrivateKey = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KioskPinKeys", x => x.CompanyId);
                    table.ForeignKey(
                        name: "FK_KioskPinKeys_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "KioskRefusedPunches",
                columns: table => new
                {
                    KioskRefusedPunchId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false, collation: "loqzen_ignore_case"),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    EventLogId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "loqzen_ignore_case"),
                    EventDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    LocationId = table.Column<int>(type: "integer", nullable: true),
                    KioskDevice = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "loqzen_ignore_case"),
                    PhotoUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true, collation: "loqzen_ignore_case"),
                    GeoLocation = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "loqzen_ignore_case"),
                    Reason = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, collation: "loqzen_ignore_case"),
                    RecordedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Tablet = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "loqzen_ignore_case"),
                    AnswersJson = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    AcceptedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    AcceptedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "loqzen_ignore_case"),
                    AcceptedByPersonId = table.Column<int>(type: "integer", nullable: true),
                    AcceptedByCompanyUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: true, collation: "loqzen_ignore_case")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KioskRefusedPunches", x => x.KioskRefusedPunchId);
                    table.ForeignKey(
                        name: "FK_KioskRefusedPunches_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_KioskRefusedPunches_CompanyId_EventLogId",
                table: "KioskRefusedPunches",
                columns: new[] { "CompanyId", "EventLogId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_KioskRefusedPunches_CompanyId_PersonId_RecordedAt",
                table: "KioskRefusedPunches",
                columns: new[] { "CompanyId", "PersonId", "RecordedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KioskPinKeys");

            migrationBuilder.DropTable(
                name: "KioskRefusedPunches");

            migrationBuilder.DropColumn(
                name: "PinChangedAt",
                table: "People");

            migrationBuilder.DropColumn(
                name: "RequirePinSince",
                table: "Locations");
        }
    }
}
