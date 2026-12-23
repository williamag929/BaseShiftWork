using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ShiftWork.Api.Data;

namespace ShiftWork.DataCopy;

public static class Tool
{
    public static async Task<int> Main()
    {
        try
        {
            var from = new DbContextOptionsBuilder<ShiftWorkContext>().UseSqlServer(Need("SOURCE_SQLSERVER", s => new SqlConnectionStringBuilder(s)), o => o.CommandTimeout(600));
            var to = new DbContextOptionsBuilder<ShiftWorkContext>();
            to.UseLoqzenDatabase(Need("DB_CONNECTION_STRING", s => new NpgsqlConnectionStringBuilder(s)));

            await using var source = new ShiftWorkContext(from.Options);
            await using var target = new ShiftWorkContext(to.Options);
            await DatabaseCopy.RunAsync(source, target, Console.Out);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex is CopyException ? ex.Message : $"{ex.GetType().Name}: {ex.GetBaseException().Message}");
            Console.Error.WriteLine("No data was copied.");
            return 1;
        }
    }

    private static string Need(string name, Func<string, object> parse)
    {
        if (Environment.GetEnvironmentVariable(name) is not { Length: > 0 } value) throw new CopyException($"{name} is not set.");
        // The original error can show a piece of the password.
        try { parse(value); }
        catch (Exception) { throw new CopyException($"{name} is not written as a connection string of its database."); }
        return value;
    }
}
