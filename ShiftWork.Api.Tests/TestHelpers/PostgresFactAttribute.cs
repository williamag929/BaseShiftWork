using Xunit;

namespace ShiftWork.Api.Tests.TestHelpers;

/// <summary>For what only PostgreSQL can show. Without TEST_POSTGRES the run lists it as skipped.</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (TestDatabase.Server == null) Skip = "Needs PostgreSQL: set TEST_POSTGRES.";
    }
}
