using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class StoreRequirements : Migration
    {
        // Every statement can run again: a database that has an earlier form of this migration gets what it lacks.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE "Companies" ADD COLUMN IF NOT EXISTS "ClosedAt" timestamp without time zone;
                """);

            migrationBuilder.Sql("""
                ALTER TABLE "People" ADD COLUMN IF NOT EXISTS "ErasedAt" timestamp without time zone;
                """);

            migrationBuilder.Sql("""
                ALTER TABLE "People" ADD COLUMN IF NOT EXISTS "ReturnedAt" timestamp without time zone;
                """);

            migrationBuilder.Sql("""
                CREATE TABLE IF NOT EXISTS "PendingDepartureNotices" (
                    "PendingDepartureNoticeId" bigint GENERATED ALWAYS AS IDENTITY,
                    "Attempts" integer NOT NULL,
                    "CompanyId" character varying(450) COLLATE loqzen_ignore_case NOT NULL,
                    "CreatedAt" timestamp without time zone NOT NULL,
                    "Name" character varying(450) COLLATE loqzen_ignore_case NOT NULL,
                    "NextAttemptAt" timestamp without time zone NOT NULL,
                    CONSTRAINT "PK_PendingDepartureNotices" PRIMARY KEY ("PendingDepartureNoticeId")
                );
                """);

            migrationBuilder.Sql("""
                CREATE TABLE IF NOT EXISTS "ErrorReports" (
                    "ErrorReportId" bigint GENERATED ALWAYS AS IDENTITY,
                    "App" character varying(10) COLLATE loqzen_ignore_case NOT NULL,
                    "AppVersion" character varying(30) COLLATE loqzen_ignore_case NOT NULL,
                    "CompanyId" character varying(450) COLLATE loqzen_ignore_case,
                    "Count" integer NOT NULL,
                    "DeviceModel" character varying(100) COLLATE loqzen_ignore_case,
                    "Fatal" boolean NOT NULL,
                    "Fingerprint" character varying(64) COLLATE loqzen_ignore_case NOT NULL,
                    "FirstSeen" timestamp without time zone NOT NULL,
                    "LastSeen" timestamp without time zone NOT NULL,
                    "Message" character varying(500) COLLATE loqzen_ignore_case NOT NULL,
                    "OsVersion" character varying(30) COLLATE loqzen_ignore_case,
                    "Platform" character varying(20) COLLATE loqzen_ignore_case NOT NULL,
                    "Screen" character varying(200) COLLATE loqzen_ignore_case,
                    "Stack" character varying(4000) COLLATE loqzen_ignore_case,
                    CONSTRAINT "PK_ErrorReports" PRIMARY KEY ("ErrorReportId")
                );
                """);

            migrationBuilder.Sql("""
                CREATE TABLE IF NOT EXISTS "PendingFileDeletions" (
                    "PendingFileDeletionId" bigint GENERATED ALWAYS AS IDENTITY,
                    "Attempts" integer NOT NULL,
                    "Bucket" character varying(100) COLLATE loqzen_ignore_case NOT NULL,
                    "CreatedAt" timestamp without time zone NOT NULL,
                    "Key" character varying(1024) COLLATE loqzen_ignore_case NOT NULL,
                    "NextAttemptAt" timestamp without time zone NOT NULL,
                    CONSTRAINT "PK_PendingFileDeletions" PRIMARY KEY ("PendingFileDeletionId")
                );
                """);

            migrationBuilder.Sql("""
                ALTER TABLE "PendingDepartureNotices" ADD COLUMN IF NOT EXISTS "Attempts" integer NOT NULL DEFAULT 0;
                """);

            migrationBuilder.Sql("""
                ALTER TABLE "PendingDepartureNotices" ADD COLUMN IF NOT EXISTS "NextAttemptAt" timestamp without time zone NOT NULL DEFAULT TIMESTAMP '2000-01-01';
                """);

            migrationBuilder.Sql("""
                ALTER TABLE "PendingDepartureNotices" ALTER COLUMN "Attempts" DROP DEFAULT;
                ALTER TABLE "PendingDepartureNotices" ALTER COLUMN "NextAttemptAt" DROP DEFAULT;
                """);

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_ErrorReports_Fingerprint_AppVersion" ON "ErrorReports" ("Fingerprint", "AppVersion");
                """);

            migrationBuilder.Sql("""
                CREATE INDEX IF NOT EXISTS "IX_ErrorReports_FirstSeen" ON "ErrorReports" ("FirstSeen");
                """);

            migrationBuilder.Sql("""
                CREATE INDEX IF NOT EXISTS "IX_ErrorReports_LastSeen" ON "ErrorReports" ("LastSeen");
                """);

            migrationBuilder.Sql("""
                CREATE INDEX IF NOT EXISTS "IX_PendingFileDeletions_NextAttemptAt" ON "PendingFileDeletions" ("NextAttemptAt");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TABLE IF EXISTS "ErrorReports";
                """);
            migrationBuilder.Sql("""
                DROP TABLE IF EXISTS "PendingDepartureNotices";
                """);
            migrationBuilder.Sql("""
                DROP TABLE IF EXISTS "PendingFileDeletions";
                """);
            migrationBuilder.Sql("""
                ALTER TABLE "People" DROP COLUMN IF EXISTS "ErasedAt";
                """);
            migrationBuilder.Sql("""
                ALTER TABLE "People" DROP COLUMN IF EXISTS "ReturnedAt";
                """);
            migrationBuilder.Sql("""
                ALTER TABLE "Companies" DROP COLUMN IF EXISTS "ClosedAt";
                """);
        }
    }
}
