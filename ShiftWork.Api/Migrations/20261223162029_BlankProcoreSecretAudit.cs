using Microsoft.EntityFrameworkCore.Migrations;
using ShiftWork.Api.Services;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class BlankProcoreSecretAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The audit history records that the Procore credentials changed, by whom and when; not their values.
            migrationBuilder.Sql(ProcoreSecretsUpgrade.BlankAuditSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
