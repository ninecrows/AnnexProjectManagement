using System.Globalization;
using System.Text;
using AnnexPlanning.Core.Model;

namespace AnnexPlanning.Core.Persistence;

/// <summary>
/// Writes cabinets back to Cabinets.json as standard JSON, one cabinet per line, in the same shape the file already
/// uses: <c>{ "cabinets": { "1": { "w": 36, "d": 24, "h": 34.5, "type": "2 Doors", "loc": "low" }, ... } }</c>.
/// The first save keeps the original as Cabinets.json.bak.
/// </summary>
public static class CabinetsWriter
{
    public static string Serialize(IEnumerable<ItemDefinition> items)
    {
        var list = items.ToList();
        var sb = new StringBuilder();
        sb.Append("{\n    \"cabinets\": {\n");
        for (int i = 0; i < list.Count; i++)
        {
            var d = list[i];
            sb.Append("        ")
              .Append(Quote(d.Id)).Append(": { ")
              .Append("\"w\": ").Append(Num(d.Width)).Append(", ")
              .Append("\"d\": ").Append(Num(d.Depth)).Append(", ")
              .Append("\"h\": ").Append(Num(d.Height)).Append(", ")
              .Append("\"type\": ").Append(Quote(d.Type)).Append(", ")
              .Append("\"loc\": ").Append(d.Mount == MountType.Wall ? "\"high\"" : "\"low\"")
              .Append(" }")
              .Append(i < list.Count - 1 ? ",\n" : "\n");
        }
        sb.Append("    }\n}\n");
        return sb.ToString();
    }

    public static void Save(string path, IEnumerable<ItemDefinition> items)
    {
        var backup = path + ".bak";
        if (File.Exists(path) && !File.Exists(backup)) File.Copy(path, backup);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(items));
        File.Move(tmp, path, overwrite: true);
    }

    private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Quote(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': break;
                case '\t': sb.Append("\\t"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.Append('"').ToString();
    }
}
