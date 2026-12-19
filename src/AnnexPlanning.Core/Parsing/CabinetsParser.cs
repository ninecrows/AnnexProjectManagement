using System.Globalization;
using System.Text.RegularExpressions;
using AnnexPlanning.Core.Model;

namespace AnnexPlanning.Core.Parsing;

/// <summary>
/// Reads Cabinets.json. The file is JSON-like rather than strict JSON (unquoted keys, an extra brace level,
/// numbers with leading zeros), so instead of a JSON parser this looks for every entry of the form
/// <c>"id": { "w": 36, "d": 24, "h": 34.5, "type": "corner", loc: "high" }</c> wherever it appears.
/// Strict JSON in the same shape reads the same way.
/// Recognised fields: w/width, d/depth, h/height (inches unless a ' or " is given), type, loc ("high" = wall mounted).
/// </summary>
public static partial class CabinetsParser
{
    [GeneratedRegex(@"""(?<id>[^""\\]+)""\s*:\s*\{(?<body>[^{}]*)\}")]
    private static partial Regex EntryRegex();

    [GeneratedRegex(@"""?(?<key>[A-Za-z_][A-Za-z0-9_]*)""?\s*:\s*(?:""(?<str>[^""]*)""|'(?<str>[^']*)'|(?<num>-?(?:\d+(?:\.\d+)?|\.\d+))\s*(?<unit>'|"")?)")]
    private static partial Regex FieldRegex();

    public static (List<ItemDefinition> Items, List<Diagnostic> Diagnostics) ParseFile(string path) =>
        Parse(File.ReadAllText(path), Path.GetFileName(path));

    public static (List<ItemDefinition> Items, List<Diagnostic> Diagnostics) Parse(string text, string source = "Cabinets.json")
    {
        var items = new List<ItemDefinition>();
        var diags = new List<Diagnostic>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match entry in EntryRegex().Matches(text))
        {
            var id = entry.Groups["id"].Value.Trim();
            var line = LineOf(text, entry.Index);
            double? w = null, d = null, h = null;
            string type = "", loc = "";

            foreach (Match f in FieldRegex().Matches(entry.Groups["body"].Value))
            {
                var key = f.Groups["key"].Value.ToLowerInvariant();
                if (f.Groups["num"].Success)
                {
                    var value = double.Parse(f.Groups["num"].Value, CultureInfo.InvariantCulture);
                    if (f.Groups["unit"].Value == "'") value *= 12;
                    switch (key)
                    {
                        case "w" or "width": w = value; break;
                        case "d" or "depth": d = value; break;
                        case "h" or "height": h = value; break;
                    }
                }
                else
                {
                    var str = f.Groups["str"].Value.Trim();
                    switch (key)
                    {
                        case "type": type = str; break;
                        case "loc" or "location" or "mount": loc = str; break;
                    }
                }
            }

            if (w is null || d is null || h is null)
            {
                diags.Add(new(Severity.Warning, $"Cabinet \"{id}\" is missing w, d or h and was skipped.", source, line));
                continue;
            }
            if (!seen.Add(id))
            {
                diags.Add(new(Severity.Warning, $"Cabinet \"{id}\" appears more than once; the later entry was skipped.", source, line));
                continue;
            }

            var mount = loc.Equals("high", StringComparison.OrdinalIgnoreCase) || loc.Equals("wall", StringComparison.OrdinalIgnoreCase)
                ? MountType.Wall
                : MountType.Floor;
            items.Add(new ItemDefinition(id, w.Value, d.Value, h.Value, type, mount));
        }

        if (items.Count == 0)
            diags.Add(new(Severity.Warning, "No cabinets found.", source));
        return (items, diags);
    }

    private static int LineOf(string text, int index)
    {
        int line = 1;
        for (int i = 0; i < index && i < text.Length; i++) if (text[i] == '\n') line++;
        return line;
    }
}
