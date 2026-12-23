using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class KioskQuestionCompanyText : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "CompanyId",
                table: "KioskQuestions",
                type: "text",
                nullable: false,
                collation: "loqzen_ignore_case",
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<string>(
                name: "QuestionText",
                table: "KioskAnswers",
                type: "text",
                nullable: true,
                collation: "loqzen_ignore_case");

            // Not unique: older rows may repeat a question for a punch, and none is deleted.
            migrationBuilder.CreateIndex(
                name: "IX_KioskAnswers_ShiftEventId",
                table: "KioskAnswers",
                column: "ShiftEventId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_KioskAnswers_ShiftEventId", table: "KioskAnswers");
            migrationBuilder.DropColumn(name: "QuestionText", table: "KioskAnswers");

            // PostgreSQL does not turn text back into integer by itself. It fails, changing nothing, if a company with a text id has questions.
            migrationBuilder.Sql("""
                ALTER TABLE "KioskQuestions" ALTER COLUMN "CompanyId" TYPE integer USING "CompanyId"::integer;
                """);
        }
    }
}
