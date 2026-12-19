using System.Text.RegularExpressions;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Units;

namespace AnnexPlanning.Core.Parsing;

/// <summary>
/// Reads the ad-hoc Walls.txt format. Recognised lines (case-insensitive keywords, quotes around names optional):
/// <code>
/// WallThickness: 5"
/// Ceiling 7.435'
/// Datum "A"/L
/// wall "A" horiz 8.94' to "F"/B "B"/B          (horiz|vert optional; up|down|left|right optional hint)
/// wall "E" horiz 14' to "NC"/L "F"/T-30"       (-30" = 30" in from that end; -?? = somewhere along it)
/// door in "A" @ 0L 37" x 6.875'                 (position from an end, then width x height)
/// window "B" @ 15"+37"+22"B 37.5"x53" ^ 28.5"   (^ = sill height)
/// window in "NA" ??L 5.175' x 4.9' ^ 12"        (?? = position not measured yet)
/// </code>
/// Anything unrecognised becomes a warning rather than an error.
/// </summary>
public static partial class WallsParser
{
    private const string Expr = LengthParser.ExpressionPattern;
    private const string Term = LengthParser.TermPattern;
    private const string Name = @"""?([A-Za-z0-9_]+)""?";

    [GeneratedRegex(@"^wall\s*thickness\b\s*:?\s*(" + Expr + ")", RegexOptions.IgnoreCase)]
    private static partial Regex ThicknessRegex();

    [GeneratedRegex(@"^ceiling(?:\s*height)?\b\s*:?\s*(" + Expr + ")", RegexOptions.IgnoreCase)]
    private static partial Regex CeilingRegex();

    [GeneratedRegex(@"^datum\b\s*:?\s*" + Name + @"\s*/\s*([LRTB])\b", RegexOptions.IgnoreCase)]
    private static partial Regex DatumRegex();

    [GeneratedRegex(@"^wall\s+" + Name + @"\s*(?:(horiz\w*|vert\w*)\s*)?(" + Expr + @")\s*(?:(up|down|left|right)\b\s*)?(?:to\b(.*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex WallRegex();

    [GeneratedRegex(Name + @"\s*/\s*([LRTB])(?![A-Za-z])(?:\s*-\s*(\?\?|" + Expr + "))?")]
    private static partial Regex RefRegex();

    [GeneratedRegex(@"^(door|window)\s+(?:in\s+)?" + Name + @"\s*(?:@\s*)?(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex OpeningRegex();

    [GeneratedRegex("(" + Term + @")\s*([LRTB])?\s*[xX]\s*(" + Term + ")")]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"(\?\?|" + Expr + @")\s*/?\s*([LRTB])?")]
    private static partial Regex PositionRegex();

    [GeneratedRegex(@"\^\s*(" + Expr + ")")]
    private static partial Regex SillRegex();

    [GeneratedRegex(@"\b(?:opens?|swings?)\s+(?:to(?:ward)?\s+|the\s+)?(up|down|left|right)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OpensRegex();

    [GeneratedRegex(@"\bhinged?\s+(?:on\s+|at\s+)?(?:the\s+)?(left|right|top|bottom|up|down|L|R|T|B)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HingeRegex();

    public static WallsDocument ParseFile(string path) => Parse(File.ReadAllText(path), Path.GetFileName(path));

    public static WallsDocument Parse(string text, string source = "Walls.txt")
    {
        var doc = new WallsDocument();
        bool sawThickness = false, sawCeiling = false;
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            int lineNo = i + 1;
            var line = StripComment(lines[i]).Trim();
            if (line.Length == 0) continue;

            Match m;
            if ((m = ThicknessRegex().Match(line)).Success)
            {
                doc.WallThickness = LengthParser.Parse(m.Groups[1].Value);
                sawThickness = true;
            }
            else if ((m = CeilingRegex().Match(line)).Success)
            {
                doc.CeilingHeight = LengthParser.Parse(m.Groups[1].Value);
                sawCeiling = true;
            }
            else if ((m = DatumRegex().Match(line)).Success)
            {
                doc.Datum = new DatumRef(m.Groups[1].Value, ParseEnd(m.Groups[2].Value));
            }
            else if ((m = WallRegex().Match(line)).Success)
            {
                ParseWall(m, lineNo, source, doc);
            }
            else if ((m = OpeningRegex().Match(line)).Success)
            {
                ParseOpening(m, line, lineNo, source, doc);
            }
            else
            {
                doc.Diagnostics.Add(new(Severity.Warning, $"Line not understood and skipped: {line}", source, lineNo));
            }
        }

        if (!sawThickness) doc.Diagnostics.Add(new(Severity.Info, $"No WallThickness line; using {doc.WallThickness}\".", source));
        if (!sawCeiling) doc.Diagnostics.Add(new(Severity.Info, $"No Ceiling line; using {doc.CeilingHeight}\".", source));
        if (doc.Datum is null && doc.Walls.Count > 0)
            doc.Diagnostics.Add(new(Severity.Info, $"No Datum line; wall \"{doc.Walls[0].Name}\" starts at the origin.", source));

        foreach (var dup in doc.Walls.GroupBy(w => w.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            doc.Diagnostics.Add(new(Severity.Warning, $"Wall \"{dup.Key}\" is defined {dup.Count()} times; only the first is used.", source));

        return doc;
    }

    private static string StripComment(string line)
    {
        // '#' and '//' start comments. Inch marks never use these characters.
        var hash = line.IndexOf('#');
        if (hash >= 0) line = line[..hash];
        var slashes = line.IndexOf("//", StringComparison.Ordinal);
        if (slashes >= 0) line = line[..slashes];
        return line;
    }

    private static void ParseWall(Match m, int lineNo, string source, WallsDocument doc)
    {
        var name = m.Groups[1].Value;
        Orientation? orientation = m.Groups[2].Success
            ? (m.Groups[2].Value.StartsWith("h", StringComparison.OrdinalIgnoreCase) ? Orientation.Horizontal : Orientation.Vertical)
            : null;
        var length = LengthParser.Parse(m.Groups[3].Value);
        WallDirection? direction = m.Groups[4].Success
            ? Enum.Parse<WallDirection>(m.Groups[4].Value, ignoreCase: true)
            : null;

        if (direction is not null)
        {
            var implied = direction is WallDirection.Left or WallDirection.Right ? Orientation.Horizontal : Orientation.Vertical;
            if (orientation is not null && orientation != implied)
                doc.Diagnostics.Add(new(Severity.Warning, $"Wall \"{name}\" is {orientation} but its direction hint is {direction}; the hint is ignored.", source, lineNo));
            else
                orientation = implied;
            if (orientation != implied) direction = null;
        }

        var refs = new List<WallRef>();
        var refText = m.Groups[5].Success ? m.Groups[5].Value : "";
        foreach (Match r in RefRegex().Matches(refText))
        {
            var end = ParseEnd(r.Groups[2].Value);
            var off = r.Groups[3];
            if (!off.Success) refs.Add(new WallRef(r.Groups[1].Value, end));
            else if (off.Value == "??") refs.Add(new WallRef(r.Groups[1].Value, end, 0, OffsetUnknown: true));
            else refs.Add(new WallRef(r.Groups[1].Value, end, LengthParser.Parse(off.Value)));
        }

        if (length <= 0)
            doc.Diagnostics.Add(new(Severity.Warning, $"Wall \"{name}\" has zero length.", source, lineNo));
        if (refs.Count == 0 && doc.Walls.Count > 0)
            doc.Diagnostics.Add(new(Severity.Warning, $"Wall \"{name}\" has no 'to' references, so it can't be connected to the others.", source, lineNo));

        doc.Walls.Add(new WallSpec(name, orientation, length, refs, direction, lineNo));
    }

    private static void ParseOpening(Match m, string line, int lineNo, string source, WallsDocument doc)
    {
        var kind = m.Groups[1].Value.StartsWith("d", StringComparison.OrdinalIgnoreCase) ? OpeningKind.Door : OpeningKind.Window;
        var wallName = m.Groups[2].Value;
        var rest = m.Groups[3].Value;

        var size = SizeRegex().Match(rest);
        if (!size.Success)
        {
            doc.Diagnostics.Add(new(Severity.Warning, $"Couldn't find 'width x height' in: {line}", source, lineNo));
            return;
        }

        var width = LengthParser.Parse(size.Groups[1].Value);
        var height = LengthParser.Parse(size.Groups[3].Value);

        var positions = new List<OpeningPositionRef>();
        foreach (Match p in PositionRegex().Matches(rest[..size.Index]))
        {
            double? dist = p.Groups[1].Value == "??" ? null : LengthParser.Parse(p.Groups[1].Value);
            WallEnd? end = p.Groups[2].Success ? ParseEnd(p.Groups[2].Value) : null;
            positions.Add(new OpeningPositionRef(dist, end));
        }

        // Handles lines like  @ 15" 37.5"B x 53"  where the end letter landed on the width instead of the position.
        if (size.Groups[2].Success)
        {
            var end = ParseEnd(size.Groups[2].Value);
            if (positions.Count > 0 && positions[^1].End is null)
            {
                positions[^1] = positions[^1] with { End = end };
                doc.Diagnostics.Add(new(Severity.Info, $"Read the '{end}' after the width as belonging to the position before it.", source, lineNo));
            }
            else
            {
                doc.Diagnostics.Add(new(Severity.Warning, $"Ignored a stray '{end}' after the width.", source, lineNo));
            }
        }

        if (positions.Count == 0)
            doc.Diagnostics.Add(new(Severity.Warning, $"No position given for {kind.ToString().ToLowerInvariant()} in \"{wallName}\"; it will be centred.", source, lineNo));

        var after = rest[(size.Index + size.Length)..];
        var sill = SillRegex().Match(after);
        double? sillHeight = sill.Success ? LengthParser.Parse(sill.Groups[1].Value) : kind == OpeningKind.Door ? 0 : null;

        var opensMatch = OpensRegex().Match(after);
        var hingeMatch = HingeRegex().Match(after);
        WallDirection? opens = opensMatch.Success ? Enum.Parse<WallDirection>(opensMatch.Groups[1].Value, ignoreCase: true) : null;
        WallEnd? hinge = hingeMatch.Success ? ParseHinge(hingeMatch.Groups[1].Value) : null;

        if (kind == OpeningKind.Window && (opens is not null || hinge is not null))
            doc.Diagnostics.Add(new(Severity.Info, "Window swing and hinge aren't drawn; ignored.", source, lineNo));

        // Anything left over that isn't the sill, swing or hinge is probably a typo worth knowing about.
        var leftover = after;
        foreach (var m2 in new[] { sill, opensMatch, hingeMatch }.Where(x => x.Success).OrderByDescending(x => x.Index))
            leftover = leftover.Remove(m2.Index, m2.Length);
        if (leftover.Trim().Length > 0)
            doc.Diagnostics.Add(new(Severity.Warning, $"Ignored \"{leftover.Trim()}\" at the end of the {kind.ToString().ToLowerInvariant()} line.", source, lineNo));

        doc.Openings.Add(new OpeningSpec(kind, wallName, positions, width, height, sillHeight, lineNo, opens, hinge));
    }

    private static WallEnd ParseEnd(string s) => Enum.Parse<WallEnd>(s.Trim(), ignoreCase: true);

    private static WallEnd ParseHinge(string s) => s.Trim().ToLowerInvariant() switch
    {
        "left" or "l" => WallEnd.L,
        "right" or "r" => WallEnd.R,
        "top" or "up" or "t" => WallEnd.T,
        _ => WallEnd.B,
    };
}
