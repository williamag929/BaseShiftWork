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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "UserLocationScopes");
        }
    }
}
