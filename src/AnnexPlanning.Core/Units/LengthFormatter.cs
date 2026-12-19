using System.Globalization;

namespace AnnexPlanning.Core.Units;

public static class LengthFormatter
{
    /// <summary>Formats inches as feet and inches, e.g. 107.28 → 8' 11.3". Values under a foot are shown in inches only.</summary>
    public static string FeetInches(double inches, int decimals = 1)
    {
        var sign = inches < 0 ? "-" : "";
        var abs = Math.Abs(inches);
        var rounded = Math.Round(abs, decimals);
        var feet = (int)(rounded / 12);
        var rem = Math.Round(rounded - feet * 12, decimals);
        if (rem >= 12) { feet++; rem -= 12; }
        var fmt = decimals <= 0 ? "0" : "0." + new string('#', decimals);
        var inchText = rem.ToString(fmt, CultureInfo.InvariantCulture) + "\"";
        return feet == 0 ? sign + inchText : $"{sign}{feet}' {inchText}";
    }

    public static string Inches(double inches) => inches.ToString("0.##", CultureInfo.InvariantCulture) + "\"";
}
