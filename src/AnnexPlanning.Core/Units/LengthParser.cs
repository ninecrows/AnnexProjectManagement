using System.Globalization;
using System.Text.RegularExpressions;

namespace AnnexPlanning.Core.Units;

/// <summary>
/// Parses lengths written the way they appear in the measurement files and in the UI:
/// <c>5"</c>, <c>7.435'</c>, <c>36</c> (bare numbers are inches), <c>5' 3"</c>, <c>5'3"</c>, sums such as <c>15"+37"+22"</c>,
/// and a leading minus for the whole value (<c>-2' 6"</c>).
/// All results are in inches.
/// </summary>
public static partial class LengthParser
{
    /// <summary>Regex fragment for one length term, for use inside larger patterns.</summary>
    public const string TermPattern = @"(?:\d+(?:\.\d+)?|\.\d+)\s*(?:'|"")?";

    /// <summary>Regex fragment for a sum of terms joined by '+'.</summary>
    public const string ExpressionPattern = TermPattern + @"(?:\s*\+\s*" + TermPattern + ")*";

    [GeneratedRegex(@"\G[\s+]*(\d+(?:\.\d+)?|\.\d+)\s*('|""|ft\b|in\b)?[\s+]*", RegexOptions.IgnoreCase)]
    private static partial Regex TermRegex();

    public static bool TryParse(string? text, out double inches)
    {
        inches = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var s = text.Trim();
        if (s.StartsWith('-'))
        {
            if (!TryParse(s[1..], out var positive)) return false;
            inches = -positive;
            return true;
        }
        int pos = 0;
        bool any = false;
        while (pos < s.Length)
        {
            var m = TermRegex().Match(s, pos);
            if (!m.Success || m.Length == 0) return false;

            var value = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var unit = m.Groups[2].Value.ToLowerInvariant();
            inches += unit is "'" or "ft" ? value * 12.0 : value;
            pos = m.Index + m.Length;
            any = true;
        }
        return any;
    }

    public static double Parse(string text) =>
        TryParse(text, out var v) ? v : throw new FormatException($"Not a length: '{text}'");
}
