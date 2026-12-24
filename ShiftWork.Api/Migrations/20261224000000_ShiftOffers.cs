using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class ShiftOffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ShiftOffers",
                columns: table => new
                {
                    ShiftOfferId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CompanyId = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    RequestId = table.Column<int>(type: "integer", nullable: false),
                    PersonId = table.Column<int>(type: "integer", nullable: false),
                    OfferedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    OfferedByPersonId = table.Column<int>(type: "integer", nullable: true),
                    OfferedByCompanyUserId = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    Answer = table.Column<string>(type: "text", nullable: true, collation: "loqzen_ignore_case"),
                    AnsweredAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Holder = table.Column<string>(type: "text", nullable: false, collation: "loqzen_ignore_case"),
                    StartDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    EndDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    LocationId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftOffers", x => x.ShiftOfferId);
                    table.ForeignKey(
                        name: "FK_ShiftOffers_ReplacementRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "ReplacementRequests",
                        principalColumn: "RequestId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftOffers_CompanyId_PersonId",
                table: "ShiftOffers",
                columns: new[] { "CompanyId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftOffers_RequestId_PersonId",
                table: "ShiftOffers",
                columns: new[] { "RequestId", "PersonId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "ShiftOffers");
        }
    }
}
