using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class UserLocationScopes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UserLocationScopes",
                columns: table => new
                {
                    UserLocationScopeId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    CompanyUserId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    LocationId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserLocationScopes", x => x.UserLocationScopeId);
                    table.ForeignKey(
                        name: "FK_UserLocationScopes_CompanyUsers_CompanyUserId",
                        column: x => x.CompanyUserId,
                        principalTable: "CompanyUsers",
                        principalColumn: "CompanyUserId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserLocationScopes_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "LocationId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserLocationScopes_CompanyId_CompanyUserId_LocationId",
                table: "UserLocationScopes",
                columns: new[] { "CompanyId", "CompanyUserId", "LocationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserLocationScopes_CompanyUserId",
                table: "UserLocationScopes",
                column: "CompanyUserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserLocationScopes_LocationId",
                table: "UserLocationScopes",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_Schedules_CompanyId_LocationId_EndDate",
                table: "Schedules",
                columns: new[] { "CompanyId", "LocationId", "EndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Schedules_CompanyId_PersonId",
                table: "Schedules",
                columns: new[] { "CompanyId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleShifts_CompanyId_LocationId_EndDate",
                table: "ScheduleShifts",
                columns: new[] { "CompanyId", "LocationId", "EndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftEvents_CompanyId_LocationId_EventDate",
                table: "ShiftEvents",
                columns: new[] { "CompanyId", "LocationId", "EventDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "UserLocationScopes");
            migrationBuilder.DropIndex(name: "IX_Schedules_CompanyId_LocationId_EndDate", table: "Schedules");
            migrationBuilder.DropIndex(name: "IX_Schedules_CompanyId_PersonId", table: "Schedules");
            migrationBuilder.DropIndex(name: "IX_ScheduleShifts_CompanyId_LocationId_EndDate", table: "ScheduleShifts");
            migrationBuilder.DropIndex(name: "IX_ShiftEvents_CompanyId_LocationId_EventDate", table: "ShiftEvents");
        }
    }
}
