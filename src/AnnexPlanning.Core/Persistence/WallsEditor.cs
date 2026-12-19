using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Units;

namespace AnnexPlanning.Core.Persistence;

/// <summary>New values for a door or window, as edited in the app. <see cref="Offset"/> is from the wall's L or B end.</summary>
public sealed record OpeningEdit(double Offset, double Width, double Height, WallDirection? Opens = null, WallEnd? Hinge = null, double? SillHeight = null);

/// <summary>
/// Rewrites single lines of Walls.txt, keeping every other line, comment and blank line exactly as it was.
/// An edited opening's line is written in one canonical form, e.g.
/// <c>door in "E" @ 66"L 47.5" x 84" opens up hinge left</c> or <c>window in "B" @ 15"B 37.5" x 53" ^ 28.5"</c>.
/// </summary>
public static class WallsEditor
{
    public static string FormatOpening(OpeningKind kind, string wallName, Orientation orientation, OpeningEdit e)
    {
        string In(double v) => LengthFormatter.Inches(Math.Round(v, 2));
        var start = orientation == Orientation.Horizontal ? "L" : "B";
        var line = $"{(kind == OpeningKind.Door ? "door" : "window")} in \"{wallName}\" @ {In(Math.Max(0, e.Offset))}{start} {In(e.Width)} x {In(e.Height)}";

        if (kind == OpeningKind.Window)
        {
            if (e.SillHeight is { } sill) line += $" ^ {In(sill)}";
            return line;
        }

        if (e.Opens is { } dir) line += $" opens {dir.ToString().ToLowerInvariant()}";
        if (e.Hinge is { } h)
        {
            line += " hinge " + h switch
            {
                WallEnd.L => "left",
                WallEnd.R => "right",
                WallEnd.T => "up",
                _ => "down",
            };
        }
        return line;
    }

    /// <summary>
    /// Replaces line <paramref name="lineNumber"/> (1-based) of <paramref name="text"/>, keeping its indentation, any
    /// trailing # or // comment, and the file's line endings.
    /// </summary>
    public static string ReplaceLine(string text, int lineNumber, string newContent)
    {
        var lines = text.Split('\n');
        if (lineNumber < 1 || lineNumber > lines.Length)
            throw new ArgumentOutOfRangeException(nameof(lineNumber), $"Walls.txt has no line {lineNumber}.");

        var old = lines[lineNumber - 1];
        bool cr = old.EndsWith('\r');
        if (cr) old = old[..^1];

        var indent = old[..(old.Length - old.TrimStart().Length)];
        var comment = "";
        int hash = old.IndexOf('#'), slashes = old.IndexOf("//", StringComparison.Ordinal);
        int cut = hash < 0 ? slashes : slashes < 0 ? hash : Math.Min(hash, slashes);
        if (cut >= 0) comment = " " + old[cut..].TrimEnd();

        lines[lineNumber - 1] = indent + newContent + comment + (cr ? "\r" : "");
        return string.Join('\n', lines);
    }

    /// <summary>Writes Walls.txt, keeping the original as Walls.txt.bak the first time.</summary>
    public static void Save(string path, string text)
    {
        var backup = path + ".bak";
        if (File.Exists(path) && !File.Exists(backup)) File.Copy(path, backup);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }
}
