using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ShiftWork.Api.Data
{
    // Provides a design-time factory so `dotnet ef` can create the DbContext
    // without executing Program.cs (and without requiring env vars).
    public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ShiftWorkContext>
    {
        public ShiftWorkContext CreateDbContext(string[] args)
        {
            var connectionString = Environment.GetEnvironmentVariable("DB_CONNECTION_STRING")
                ?? "Host=localhost;Database=loqzen;Username=postgres";
            var options = new DbContextOptionsBuilder<ShiftWorkContext>();
            options.UseLoqzenDatabase(connectionString);
            return new ShiftWorkContext(options.Options);
        }
    }
}
