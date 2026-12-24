using System.Linq;
using System.Text.RegularExpressions;

namespace ShiftWork.Api.Helpers
{
    /// <summary>
    /// Takes out of an error text what could say who or where: addresses, tokens, numbers, quoted values and the
    /// query of a link. The apps do the same before sending; this is the one that counts.
    /// </summary>
    public static class ReportScrubber
    {
        // NonBacktracking: whoever calls chooses the text, and it must not be able to make a pattern slow.
        private const RegexOptions Options = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;

        private static readonly Regex Query = new(@"((?:\b[a-z][a-z0-9+.\-]*://|/)[^\s?#""'()<>]*)[?#][^\s""'()<>]*", Options | RegexOptions.IgnoreCase);
        private static readonly Regex Position = new(@"(:[0-9]+){1,2}$", Options);
        private static readonly Regex Bearer = new(@"\bbearer\s+[A-Za-z0-9._~+/=\-]+", Options | RegexOptions.IgnoreCase);
        private static readonly Regex Jwt = new(@"eyJ[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]*", Options);
        private static readonly Regex PushToken = new(@"Expo(?:nent)?PushToken\[[^\]]*\]", Options);
        private static readonly Regex Email = new(@"[\p{L}\p{M}\p{N}._%+\-]+@[\p{L}\p{M}\p{N}.\-]+\.\p{L}{2,}", Options);
        private static readonly Regex Uuid = new(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", Options);
        private static readonly Regex Long = new(@"[A-Za-z0-9_\-]{32,}", Options);
        private static readonly Regex DoubleQuoted = new(@"""[^""\r\n]*""", Options);
        private static readonly Regex SingleQuoted = new(@"'[^'\r\n]*'", Options);
        // A name in the code, such as a property that is missing, is what makes the error readable.
        private static readonly Regex Identifier = new(@"^'[A-Za-z_$][A-Za-z0-9_$.]*'$", Options);
        private static readonly Regex Coordinate = new(@"-?[0-9]{1,3}\.[0-9]{3,}", Options);
        private static readonly Regex Phone = new(@"[0-9][0-9 ().\-]{7,}[0-9]", Options);
        // The first alternative keeps the line and column of a stack trace.
        private static readonly Regex Digits = new(@"(:[0-9]+:[0-9]+)(\)|\r?$)|[0-9]{4,}", Options | RegexOptions.Multiline);

        public static string Clean(string text)
        {
            text = Query.Replace(text, m => m.Groups[1].Value + Position.Match(m.Value).Value);
            text = Bearer.Replace(text, "Bearer [token]");
            text = Jwt.Replace(text, "[token]");
            text = PushToken.Replace(text, "[token]");
            text = Email.Replace(text, "[email]");
            text = Uuid.Replace(text, "[id]");
            text = Long.Replace(text, m => m.Value.Any(char.IsAsciiDigit) && m.Value.Any(char.IsAsciiLetter) ? "[token]" : m.Value);
            text = DoubleQuoted.Replace(text, "\"[text]\"");
            text = SingleQuoted.Replace(text, m => Identifier.IsMatch(m.Value) ? m.Value : "'[text]'");
            text = Coordinate.Replace(text, "[number]");
            text = Phone.Replace(text, "[number]");
            return Digits.Replace(text, m => m.Groups[1].Success ? m.Value : "[number]");
        }
    }
}
