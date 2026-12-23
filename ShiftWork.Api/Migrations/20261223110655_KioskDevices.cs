using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class KioskDevices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "KioskRequireDeviceKey",
                table: "CompanySettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "KioskDevices",
                columns: table => new
                {
                    KioskDeviceId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false, collation: "loqzen_ignore_case"),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "loqzen_ignore_case"),
                    CodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "loqzen_ignore_case"),
                    CodeExpiresAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    KeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "loqzen_ignore_case"),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    ActivatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastSeenAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    LastLocationId = table.Column<int>(type: "integer", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KioskDevices", x => x.KioskDeviceId);
                    table.ForeignKey(
                        name: "FK_KioskDevices_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "CompanyId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_KioskDevices_CodeHash",
                table: "KioskDevices",
                column: "CodeHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_KioskDevices_CompanyId",
                table: "KioskDevices",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_KioskDevices_KeyHash",
                table: "KioskDevices",
                column: "KeyHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KioskDevices");

            migrationBuilder.DropColumn(
                name: "KioskRequireDeviceKey",
                table: "CompanySettings");
        }
    }
}
