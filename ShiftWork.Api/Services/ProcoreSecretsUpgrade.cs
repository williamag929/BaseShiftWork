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
        /// <summary>Removes the two values from the audit history. The rows stay, with who and when.</summary>
        public const string BlankAuditSql = """
            UPDATE "AuditHistories" SET "OldValue" = NULL, "NewValue" = NULL
            WHERE "EntityName" = 'ProcoreConnection' AND "FieldName" IN ('ClientSecret', 'AccessToken')
              AND ("OldValue" IS NOT NULL OR "NewValue" IS NOT NULL);
            UPDATE "AuditHistories" SET "Metadata" = ("Metadata"::jsonb || jsonb_build_object('ClientSecret', NULL))::text
            WHERE CASE WHEN "EntityName" = 'ProcoreConnection' AND "Metadata" IS NOT NULL
                       THEN ("Metadata"::jsonb ->> 'ClientSecret') IS NOT NULL ELSE false END;
            UPDATE "AuditHistories" SET "Metadata" = ("Metadata"::jsonb || jsonb_build_object('AccessToken', NULL))::text
            WHERE CASE WHEN "EntityName" = 'ProcoreConnection' AND "Metadata" IS NOT NULL
                       THEN ("Metadata"::jsonb ->> 'AccessToken') IS NOT NULL ELSE false END;
            """;

        public static async Task AtStartAsync(ShiftWorkContext context, ProcoreSecrets secrets, Action<string> warn)
        {
            try
            {
                await RunAsync(context, secrets);
            }
            catch (Exception ex)
            {
                warn($"⚠ Encrypting the stored Procore credentials failed: {ex.Message}");
            }
        }

        public static async Task RunAsync(ShiftWorkContext context, ProcoreSecrets secrets)
        {
            if (!context.Database.IsRelational()) return;
            // Also here, and not only in the migration: rows copied from another database arrive after it has run.
            await context.Database.ExecuteSqlRawAsync(BlankAuditSql.Replace("{", "{{").Replace("}", "}}"));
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
