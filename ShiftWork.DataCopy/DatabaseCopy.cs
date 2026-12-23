using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using ShiftWork.Api.Data;
using ShiftWork.Api.Services;

namespace ShiftWork.DataCopy;

/// <summary>A reason not to copy, written for the person who runs the tool.</summary>
public class CopyException(string message) : Exception(message);

/// <summary>
/// Copies every table of the old database to an empty PostgreSQL. Everything happens in one transaction that is
/// saved only after the new one was read again and compared. The old database is only read, and nobody can write in it meanwhile.
/// </summary>
public static class DatabaseCopy
{
    public const string LastSqlServerMigration = "20261223030042_AddClockReminders";
    private const string History = "__EFMigrationsHistory";

    private sealed record Old(DbConnection Connection, DbTransaction Hold);
    private sealed record Column(string Name, string StoreType);
    private sealed record Table(string Name, IReadOnlyList<Column> Columns)
    {
        public string Select => $"SELECT {string.Join(", ", Columns.Select(c => Quote(c.Name)))} FROM {Quote(Name)}";
        public string Copy => $"COPY {Quote(Name)} ({string.Join(", ", Columns.Select(c => Quote(c.Name)))}) FROM STDIN (FORMAT BINARY)";
    }

    public static async Task RunAsync(ShiftWorkContext source, ShiftWorkContext target, TextWriter log)
    {
        source.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        await source.Database.OpenConnectionAsync();
        // Keeps what was already read as it is until the end. Without it, a punch that arrives in the middle would be lost.
        await using var hold = await source.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var old = new Old(source.Database.GetDbConnection(), hold.GetDbTransaction());
        await CheckVersionAsync(source, old);

        var tables = target.Model.GetRelationalModel().Tables.OrderBy(t => t.Name)
            .Select(t => new Table(t.Name, t.Columns.Select(c => new Column(c.Name, c.StoreType)).ToList())).ToList();
        await CheckColumnsAsync(old, tables, log);

        await target.Database.MigrateAsync();
        await target.Database.OpenConnectionAsync();
        await using var transaction = await target.Database.BeginTransactionAsync();
        var fresh = (NpgsqlConnection)target.Database.GetDbConnection();
        var used = new List<string>();
        foreach (var table in tables)
            if (await CountAsync(fresh, null, table.Name) > 0) used.Add(table.Name);
        if (used.Count > 0)
            throw new CopyException($"The new database already has data ({string.Join(", ", used.Take(3))}{(used.Count > 3 ? "..." : "")}). Copy before the API starts for the first time, into an empty database.");

        // Tables point at each other in circles, so the links are checked at the end instead of row by row.
        await RunSqlAsync(fresh, "SET LOCAL session_replication_role = replica");
        var (rows, filled) = (0, 0);
        foreach (var table in tables)
        {
            var copied = await CopyTableAsync(old, fresh, table);
            await CompareAsync(fresh, table, copied);
            if (copied.Count == 0) continue;
            log.WriteLine($"{copied.Count,8}  {table.Name}");
            rows += copied.Count;
            filled++;
        }
        await RunSqlAsync(fresh, "SET LOCAL session_replication_role = origin");

        await CheckLinksAsync(fresh, target.Model);
        await ContinueNumbersAsync(source, old, fresh);
        await CompareHoursAsync(source, target, log);

        await transaction.CommitAsync();
        log.WriteLine($"Copied. {rows} rows in {filled} tables, the same in both databases.");
    }

    private static async Task CheckVersionAsync(ShiftWorkContext source, Old old)
    {
        if (!source.Database.IsSqlServer()) return;
        var last = await ScalarAsync(old.Connection, old.Hold, $"SELECT MAX(\"MigrationId\") FROM {Quote(History)}") as string;
        if (last != LastSqlServerMigration)
            throw new CopyException($"The old database is at {last ?? "no version"} and has to be at {LastSqlServerMigration}. Start the last SQL Server version of the API once, stop it, and copy again.");
    }

    private static async Task CheckColumnsAsync(Old old, List<Table> tables, TextWriter log)
    {
        var found = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        await using (var command = Command(old.Connection, old.Hold, "SELECT c.TABLE_NAME, c.COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS c JOIN INFORMATION_SCHEMA.TABLES t ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME WHERE t.TABLE_TYPE = 'BASE TABLE' AND c.TABLE_SCHEMA IN ('dbo', 'public')"))
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync())
            {
                if (!found.TryGetValue(reader.GetString(0), out var columns)) found[reader.GetString(0)] = columns = new(StringComparer.OrdinalIgnoreCase);
                columns.Add(reader.GetString(1));
            }

        var missing = tables.SelectMany(t => t.Columns.Where(c => !found.TryGetValue(t.Name, out var columns) || !columns.Contains(c.Name)).Select(c => $"{t.Name}.{c.Name}")).ToList();
        if (missing.Count > 0) throw new CopyException($"The old database does not have {string.Join(", ", missing)}.");

        foreach (var (name, columns) in found.Where(f => f.Key != History))
        {
            if (tables.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } table)
            {
                if (await CountAsync(old.Connection, old.Hold, name) is > 0 and var rows) log.WriteLine($"NOT COPIED: table {name}, {rows} rows. Loqzen does not use it.");
                continue;
            }
            foreach (var column in columns.Except(table.Columns.Select(c => c.Name), StringComparer.OrdinalIgnoreCase))
                if (await CountAsync(old.Connection, old.Hold, name, $" WHERE {Quote(column)} IS NOT NULL") is > 0 and var rows) log.WriteLine($"NOT COPIED: column {name}.{column}, {rows} values. Loqzen does not use it.");
        }
    }

    private static async Task<List<string>> CopyTableAsync(Old old, NpgsqlConnection fresh, Table table)
    {
        var hashes = new List<string>();
        try
        {
            await using var writer = await fresh.BeginBinaryImportAsync(table.Copy);
            await ReadAsync(old.Connection, old.Hold, table, async row =>
            {
                await writer.StartRowAsync();
                for (var i = 0; i < row.Length; i++)
                    if (row[i] is { } value) await writer.WriteAsync(value, table.Columns[i].StoreType.Split('(')[0]);
                    else await writer.WriteNullAsync();
                hashes.Add(Values.Hash(row));
            });
            await writer.CompleteAsync();
        }
        catch (PostgresException ex)
        {
            throw new CopyException($"{table.Name}: {ex.MessageText}. {ex.Where}");
        }
        catch (Exception ex)
        {
            throw new CopyException($"{table.Name}: {ex.GetBaseException().Message}");
        }
        return hashes;
    }

    private static async Task CheckLinksAsync(NpgsqlConnection fresh, IModel model)
    {
        var broken = new List<string>();
        foreach (var link in model.GetRelationalModel().Tables.SelectMany(t => t.ForeignKeyConstraints))
        {
            var pairs = link.Columns.Zip(link.PrincipalColumns).ToList();
            var orphans = (long)(await ScalarAsync(fresh, null, $"""
                SELECT count(*) FROM {Quote(link.Table.Name)} a WHERE {string.Join(" AND ", pairs.Select(p => $"a.{Quote(p.First.Name)} IS NOT NULL"))}
                AND NOT EXISTS (SELECT 1 FROM {Quote(link.PrincipalTable.Name)} b WHERE {string.Join(" AND ", pairs.Select(p => $"b.{Quote(p.Second.Name)} = a.{Quote(p.First.Name)}"))})
                """))!;
            if (orphans > 0) broken.Add($"{link.Table.Name}.{string.Join("+", pairs.Select(p => p.First.Name))}: {orphans} rows point at {link.PrincipalTable.Name} that do not exist");
        }
        if (broken.Count > 0) throw new CopyException(string.Join(Environment.NewLine, broken));
    }

    private static async Task CompareAsync(NpgsqlConnection fresh, Table table, List<string> copied)
    {
        var now = new List<string>();
        await ReadAsync(fresh, null, table, row => { now.Add(Values.Hash(row)); return Task.CompletedTask; });
        now.Sort(StringComparer.Ordinal);
        copied.Sort(StringComparer.Ordinal);
        if (!now.SequenceEqual(copied)) throw new CopyException($"{table.Name} is not the same after copying.");
    }

    /// <summary>New rows go on from the last number that was ever given, not from the last one that is left.</summary>
    private static async Task ContinueNumbersAsync(ShiftWorkContext source, Old old, NpgsqlConnection fresh)
    {
        var numbered = new List<(string Table, string Column)>();
        await using (var command = Command(fresh, null, "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = 'public' AND is_identity = 'YES'"))
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) numbered.Add((reader.GetString(0), reader.GetString(1)));

        foreach (var (table, column) in numbered)
        {
            var last = Convert.ToInt64(await ScalarAsync(fresh, null, $"SELECT coalesce(max({Quote(column)}), 0) FROM {Quote(table)}"));
            if (source.Database.IsSqlServer())
                last = await ScalarAsync(old.Connection, old.Hold, $"SELECT IDENT_CURRENT('{Quote(table)}')") is decimal given
                    ? Math.Max(last, (long)given)
                    : throw new CopyException($"{table}: the old database does not say which was the last number it gave.");
            await RunSqlAsync(fresh, $"SELECT setval(pg_get_serial_sequence('{Quote(table)}', '{column}'), {last + 1}, false)");
        }
    }

    private static async Task CompareHoursAsync(ShiftWorkContext source, ShiftWorkContext target, TextWriter log)
    {
        var now = DateTimeOffset.UtcNow;
        var before = await WorkedHours.ReadAsync(source, now);
        var after = await WorkedHours.ReadAsync(target, now);

        static string Text(IEnumerable<AttributedShift> day) => string.Join(";", day.Select(s => $"{s.Shift.WorkedMinutes}|{s.Shift.State}|{s.LocationId}|{s.AreaId}").Order());
        foreach (var key in before.Keys.Union(after.Keys))
            if (!before.TryGetValue(key, out var a) || !after.TryGetValue(key, out var b) || Text(a) != Text(b))
                throw new CopyException($"The hours of person {key.Person} on {key.Day:yyyy-MM-dd} are not the same.");

        // The mark of an approved day is made from the exact time of its punches, which lost a digit. A day that had
        // changed after its approval keeps the old mark, so it still shows as waiting.
        var (renewed, changed) = (0, 0);
        foreach (var approval in await target.ShiftSummaryApprovals.Where(a => a.ApprovedFingerprint != null).ToListAsync())
        {
            var key = (WorkedHours.Key(approval.CompanyId), approval.PersonId, DateOnly.FromDateTime(approval.Day));
            if (!before.TryGetValue(key, out var day) || !ShiftSummaryApprovalService.Matches(approval, day)) { changed++; continue; }
            approval.ApprovedFingerprint = ShiftSummaryApprovalService.Fingerprint(after[key]);
            renewed++;
        }
        await target.SaveChangesAsync();
        log.WriteLine(FormattableString.Invariant($"Hours: {after.Values.Sum(d => d.Sum(s => s.Shift.WorkedMinutes)) / 60.0:0.00} of {after.Keys.Select(k => (k.Company, k.Person)).Distinct().Count()} people, the same in both databases. {renewed} approved days keep their approval. {changed} had changed before the copy and still wait."));
    }

    private static async Task ReadAsync(DbConnection database, DbTransaction? transaction, Table table, Func<object?[], Task> row)
    {
        await using var command = Command(database, transaction, table.Select);
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
        while (await reader.ReadAsync())
        {
            var values = new object?[table.Columns.Count];
            for (var i = 0; i < values.Length; i++) values[i] = Values.Convert(reader.GetValue(i), table.Columns[i].StoreType);
            await row(values);
        }
    }

    private static string Quote(string name) => $"\"{name.Replace("\"", "\"\"")}\"";

    private static DbCommand Command(DbConnection database, DbTransaction? transaction, string sql)
    {
        var command = database.CreateCommand();
        command.CommandText = sql;
        if (transaction != null) command.Transaction = transaction;
        command.CommandTimeout = 600;
        return command;
    }

    private static async Task<long> CountAsync(DbConnection database, DbTransaction? transaction, string table, string where = "") => Convert.ToInt64(await ScalarAsync(database, transaction, $"SELECT count(*) FROM {Quote(table)}{where}"));

    private static async Task<object?> ScalarAsync(DbConnection database, DbTransaction? transaction, string sql)
    {
        await using var command = Command(database, transaction, sql);
        return await command.ExecuteScalarAsync();
    }

    private static async Task RunSqlAsync(DbConnection database, string sql)
    {
        await using var command = Command(database, null, sql);
        await command.ExecuteNonQueryAsync();
    }
}
