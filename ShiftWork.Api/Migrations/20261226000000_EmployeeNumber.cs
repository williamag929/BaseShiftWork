using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE "People" ADD COLUMN IF NOT EXISTS "EmployeeNumber" character varying(32) COLLATE loqzen_ignore_case;
                """);

            // The column's collation ignores case, so "x1" and "X1" are the same number here.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_People_CompanyId_EmployeeNumber" ON "People" ("CompanyId", "EmployeeNumber")
                    WHERE "EmployeeNumber" IS NOT NULL AND "EmployeeNumber" <> '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS "IX_People_CompanyId_EmployeeNumber";
                ALTER TABLE "People" DROP COLUMN IF EXISTS "EmployeeNumber";
                """);
        }
    }
}
