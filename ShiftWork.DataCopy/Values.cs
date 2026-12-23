using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ShiftWork.DataCopy;

/// <summary>What a value of SQL Server becomes in PostgreSQL.</summary>
public static class Values
{
    public static object? Convert(object? value, string storeType) => value switch
    {
        null or DBNull => null,
        // SQL Server ignores spaces at the end when it compares, PostgreSQL does not, and it refuses the character \0.
        string text => text.Replace("\0", string.Empty).TrimEnd(' '),
        DateTimeOffset moment => Cut(moment.UtcDateTime),
        DateTime date when storeType == "date" => DateOnly.FromDateTime(date),
        DateTime moment when storeType == "timestamp with time zone" => Cut(moment.ToUniversalTime()),
        DateTime moment => Cut(DateTime.SpecifyKind(moment, DateTimeKind.Unspecified)),
        TimeSpan span => new TimeSpan(span.Ticks - span.Ticks % TimeSpan.TicksPerMicrosecond),
        byte or short => System.Convert.ToInt32(value),
        int number when storeType == "text" => number.ToString(CultureInfo.InvariantCulture),
        float number => (double)number,
        _ => value,
    };

    // SQL Server keeps one more digit of the second.
    private static DateTime Cut(DateTime moment) => new(moment.Ticks - moment.Ticks % TimeSpan.TicksPerMicrosecond, moment.Kind);

    /// <summary>The same row gives the same text in both databases.</summary>
    public static string Hash(IEnumerable<object?> row)
    {
        var text = new StringBuilder();
        foreach (var value in row)
        {
            var part = value switch
            {
                null => "-",
                DateTime moment => moment.ToString("yyyy-MM-ddTHH:mm:ss.ffffff", CultureInfo.InvariantCulture),
                DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                decimal number => number.ToString("0.############################", CultureInfo.InvariantCulture),
                double number => number.ToString("R", CultureInfo.InvariantCulture),
                IFormattable other => other.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()!,
            };
            text.Append(value == null ? 'n' : 'v').Append(part.Length).Append(':').Append(part);
        }
        return System.Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
