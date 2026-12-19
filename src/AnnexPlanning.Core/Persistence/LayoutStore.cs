using System.Text.Json;
using System.Text.Json.Serialization;
using AnnexPlanning.Core.Model;

namespace AnnexPlanning.Core.Persistence;

/// <summary>The saved arrangement of items. Walls and the catalogue stay in their own files.</summary>
public sealed class LayoutDocument
{
    public int Version { get; set; } = 1;
    public List<PlacedItem> Items { get; set; } = new();
    public ViewMarker? View { get; set; }
}

public static class LayoutStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string Serialize(IEnumerable<PlacedItem> items, ViewMarker? view = null) =>
        JsonSerializer.Serialize(new LayoutDocument { Items = items.ToList(), View = view }, Options);

    public static LayoutDocument Deserialize(string json) =>
        JsonSerializer.Deserialize<LayoutDocument>(json, Options) ?? new LayoutDocument();

    public static void Save(string path, IEnumerable<PlacedItem> items, ViewMarker? view = null)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(items, view));
        File.Move(tmp, path, overwrite: true);
    }

    public static LayoutDocument Load(string path) => Deserialize(File.ReadAllText(path));
}
