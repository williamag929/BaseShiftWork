using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShiftWork.Api.Migrations
{
    /// <inheritdoc />
    public partial class BlankKioskPasswordAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The audit history records that this password changed, by whom and when; it has no use for its hash.
            migrationBuilder.Sql("""
                UPDATE "AuditHistories" SET "OldValue" = NULL, "NewValue" = NULL
                WHERE "EntityName" = 'CompanySettings' AND "FieldName" = 'KioskAdminPasswordHash';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
