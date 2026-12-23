using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPayPeriodStart : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "PayPeriodStart",
                table: "CompanySettings",
                type: "date",
                nullable: true);

            // Every company was created with 8 while nothing used the value. Overtime is now worked out from it,
            // and the default rule is weekly only: 0 = no daily limit.
            migrationBuilder.Sql("UPDATE CompanySettings SET DailyOvertimeThreshold = 0 WHERE DailyOvertimeThreshold = 8");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PayPeriodStart",
                table: "CompanySettings");
        }
    }
}
