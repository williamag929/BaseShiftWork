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

            migrationBuilder.Sql("""
                CREATE TABLE IF NOT EXISTS "BreakRuleVersions" (
                    "BreakRuleVersionId" integer GENERATED ALWAYS AS IDENTITY,
                    "CompanyId" text COLLATE loqzen_ignore_case NOT NULL,
                    "EffectiveFrom" date NOT NULL,
                    "Minutes" integer NOT NULL,
                    "OnceADay" boolean NOT NULL,
                    "MinHours" numeric(4,2) NOT NULL,
                    CONSTRAINT "PK_BreakRuleVersions" PRIMARY KEY ("BreakRuleVersionId")
                );
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_BreakRuleVersions_CompanyId_EffectiveFrom" ON "BreakRuleVersions" ("CompanyId", "EffectiveFrom");
                ALTER TABLE "CompanySettings" ADD COLUMN IF NOT EXISTS "PaidTimeOffTypes" character varying(100) COLLATE loqzen_ignore_case;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE "CompanySettings" DROP COLUMN IF EXISTS "PaidTimeOffTypes";
                DROP TABLE IF EXISTS "BreakRuleVersions";
                DROP INDEX IF EXISTS "IX_People_CompanyId_EmployeeNumber";
                ALTER TABLE "People" DROP COLUMN IF EXISTS "EmployeeNumber";
                """);
        }
    }
}
