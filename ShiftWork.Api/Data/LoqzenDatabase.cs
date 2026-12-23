using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ShiftWork.Api.Data
{
    public static class LoqzenDatabase
    {
        /// <summary>Compares text without looking at upper or lower case, so "Ana@x.com" and "ana@x.com" are one email.</summary>
        public const string IgnoreCase = "loqzen_ignore_case";

        // Dates are stored without a time zone: punches in UTC, planned shifts as the local time of the job site.
        // Without this switch Npgsql refuses to write a UTC date into such a column. It has to be set before Npgsql
        // is used, so every context is built through here.
        static LoqzenDatabase() => AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

        public static DbContextOptionsBuilder UseLoqzenDatabase(this DbContextOptionsBuilder options, string connectionString) =>
            options.UseNpgsql(new NpgsqlConnectionStringBuilder(Check(connectionString))
            {
                // Kerberos is not used, and asking for it writes an alarming error on every start, because its library is not in the container.
                GssEncryptionMode = GssEncryptionMode.Disable,
            }.ConnectionString);

        private static string Check(string connectionString) =>
            !connectionString.Split(';').Any(part => part.Trim().StartsWith("Host", StringComparison.OrdinalIgnoreCase))
                ? throw new InvalidOperationException("DB_CONNECTION_STRING must be for PostgreSQL 18: Host=...;Database=...;Username=...;Password=...")
                : connectionString;
    }
}
