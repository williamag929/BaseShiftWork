using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;

namespace ShiftWork.Api.Services
{
    /// <summary>
    /// Run at every start: encrypts what is still stored as typed, or under the previous key. Each value is
    /// replaced by one statement and only while it is still the one that was read, so stopping halfway loses
    /// nothing and several copies can do it at once.
    /// </summary>
    public static class ProcoreSecretsUpgrade
    {
        // Only this entity, and by company, so that the index finds the rows however long the history is.
        private const string Ours = """
            "EntityName" = 'ProcoreConnection' AND "CompanyId" IN (SELECT "CompanyId" FROM "Companies")
            """;

        /// <summary>Removes one of the two values from the audit history. The rows stay, with who and when.</summary>
        private static string BlankMetadataSql(string name)
        {
            // jsonb can't hold the NUL character, which a typed text can carry.
            const string json = """replace("Metadata" COLLATE "C", '\u0000', '\ufffd')::jsonb""";
            return $"""
                UPDATE "AuditHistories" SET "Metadata" = ({json} || jsonb_build_object('{name}', NULL))::text
                WHERE "Metadata" IS NOT NULL AND {Ours}
                  AND CASE WHEN "EntityName" = 'ProcoreConnection' AND "Metadata" IS NOT NULL
                           THEN ({json} ->> '{name}') IS NOT NULL ELSE false END
                """;
        }

        private static readonly string[] BlankAuditSql =
        {
            $"""
            UPDATE "AuditHistories" SET "OldValue" = NULL, "NewValue" = NULL
            WHERE {Ours} AND "FieldName" IN ('ClientSecret', 'AccessToken')
              AND ("OldValue" IS NOT NULL OR "NewValue" IS NOT NULL)
            """,
            BlankMetadataSql("ClientSecret"),
            BlankMetadataSql("AccessToken"),
        };

        /// <summary>Neither step stops the API, or the other one: both are tried again at the next start.</summary>
        public static async Task AtStartAsync(ShiftWorkContext context, ProcoreSecrets secrets, Action<string> warn)
        {
            if (!context.Database.IsRelational()) return;
            // The stored values first: cleaning the history can take long.
            try
            {
                await SealAsync(context, secrets);
            }
            catch (Exception ex)
            {
                warn($"⚠ Encrypting the stored Procore credentials failed: {ex.Message}");
            }
            // At every start, because rows copied from another database arrive later. It only reads this entity's rows.
            try
            {
                foreach (var sql in BlankAuditSql)
                    await context.Database.ExecuteSqlRawAsync(sql.Replace("{", "{{").Replace("}", "}}"));
            }
            catch (Exception ex)
            {
                warn($"⚠ Removing Procore values from the audit history failed: {ex.Message}");
            }
        }

        private static async Task SealAsync(ShiftWorkContext context, ProcoreSecrets secrets)
        {
            if (!secrets.HasKey) return;

            var rows = await context.ProcoreConnections.AsNoTracking()
                .Select(c => new { c.ProcoreConnectionId, c.CompanyId, c.ClientSecret, c.AccessToken })
                .ToListAsync();
            foreach (var row in rows)
            {
                var same = context.ProcoreConnections.Where(c => c.ProcoreConnectionId == row.ProcoreConnectionId);
                if (secrets.Reseal(row.CompanyId, ProcoreSecrets.ClientSecret, row.ClientSecret) is { } secret)
                    await same.Where(c => c.ClientSecret == row.ClientSecret)
                        .ExecuteUpdateAsync(set => set.SetProperty(c => c.ClientSecret, secret));
                if (secrets.Reseal(row.CompanyId, ProcoreSecrets.AccessToken, row.AccessToken) is { } token)
                    await same.Where(c => c.AccessToken == row.AccessToken)
                        .ExecuteUpdateAsync(set => set.SetProperty(c => c.AccessToken, token));
            }
        }
    }
}
