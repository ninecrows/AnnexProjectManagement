using AnnexPlanning.Core.Geometry;

namespace AnnexPlanning.Core.Model;

/// <summary>Everything the editor works on: the solved plan, the item catalogue and the items placed so far.</summary>
public sealed class Project
{
    public required string Folder { get; init; }
    public required FloorPlan Plan { get; set; }

    /// <summary>Walls.txt as loaded (or as edited since). Empty if the project has none.</summary>
    public string WallsText { get; set; } = "";
    public string WallsPath { get; set; } = "";
    /// <summary>True when a door or window was edited since loading, so Walls.txt needs writing.</summary>
    public bool WallsDirty { get; set; }

    /// <summary>
    /// Rewrites one door or window line of Walls.txt and solves the plan again. Items and the view marker are kept.
    /// </summary>
    public void EditOpening(Opening opening, Persistence.OpeningEdit edit)
    {
        if (opening.Line <= 0 || string.IsNullOrEmpty(WallsText))
            throw new InvalidOperationException("This opening didn't come from a Walls.txt line, so it can't be edited.");

        var line = Persistence.WallsEditor.FormatOpening(opening.Kind, opening.Wall.Name, opening.Wall.Orientation, edit);
        var text = Persistence.WallsEditor.ReplaceLine(WallsText, opening.Line, line);

        var doc = Parsing.WallsParser.Parse(text);
        var plan = new Layout.WallLayoutSolver().Solve(doc);

        WallsText = text;
        Plan = plan;
        WallsDirty = true;
        Diagnostics.RemoveAll(d => d.Source == "Walls.txt");
        Diagnostics.AddRange(doc.Diagnostics);
        Diagnostics.AddRange(plan.Diagnostics);
    }
    public required List<ItemDefinition> Definitions { get; init; }

    /// <summary>True when loading had to correct placed items (see <see cref="ReconcileItemHeights"/>).</summary>
    public bool ItemsAdjustedOnLoad { get; set; }

    /// <summary>True when a cabinet's size, type or mount was edited since loading, so Cabinets.json needs writing.</summary>
    public bool DefinitionsDirty { get; set; }

    public string CabinetsPath => Path.Combine(Folder, Persistence.ProjectLoader.CabinetsFileName);

    /// <summary>
    /// Replaces the cabinet with the same Id. Placed items whose height was the old default (on the floor, or top at
    /// the ceiling) move to the new default, so changing a cabinet's height or mount keeps it where it belongs.
    /// </summary>
    public void ReplaceDefinition(ItemDefinition updated)
    {
        int i = Definitions.FindIndex(d => d.Id.Equals(updated.Id, StringComparison.OrdinalIgnoreCase));
        if (i < 0) throw new ArgumentException($"No cabinet \"{updated.Id}\".", nameof(updated));
        var old = Definitions[i];
        if (old == updated) return;

        foreach (var item in Items.Where(it => it.DefinitionId.Equals(old.Id, StringComparison.OrdinalIgnoreCase)))
            if (Math.Abs(item.Elevation - DefaultElevation(old)) < 0.01) item.Elevation = DefaultElevation(updated);

        Definitions[i] = updated;
        _byId = null;
        DefinitionsDirty = true;
    }
    public List<PlacedItem> Items { get; } = new();
    /// <summary>The eye-level view marker, if one has been placed.</summary>
    public ViewMarker? View { get; set; }
    public List<Diagnostic> Diagnostics { get; } = new();

    public IReadOnlyDictionary<string, ItemDefinition> DefinitionsById =>
        _byId ??= Definitions.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, ItemDefinition>? _byId;

    public string LayoutPath => Path.Combine(Folder, "Layout.json");

    /// <summary>Default height of the bottom of an item: floor items sit on the floor; wall items hang with their top at the ceiling.</summary>
    public double DefaultElevation(ItemDefinition def) =>
        def.Mount == MountType.Wall ? Math.Max(0, Plan.CeilingHeight - def.Height) : 0;

    /// <summary>Bottoms at or above this height count as wall-hung (drawing, layer toggles, height checks).</summary>
    public const double WallItemElevation = 24;

    /// <summary>
    /// Fixes placed items whose saved height contradicts their cabinet's mount, which happens when Cabinets.json
    /// changes a cabinet between base and upper after the layout was saved: an upper sitting below
    /// <see cref="WallItemElevation"/> is hung at its default height, and a base raised to or above it goes back on
    /// the floor. Returns a description of each item moved.
    /// </summary>
    public List<string> ReconcileItemHeights()
    {
        var moved = new List<string>();
        foreach (var item in Items)
        {
            if (!DefinitionsById.TryGetValue(item.DefinitionId, out var def)) continue;
            bool hung = item.Elevation >= WallItemElevation;
            if (def.Mount == MountType.Wall && !hung || def.Mount == MountType.Floor && hung)
            {
                var from = item.Elevation;
                item.Elevation = DefaultElevation(def);
                moved.Add($"{def.Id} (bottom {from:0.##}\" → {item.Elevation:0.##}\")");
            }
        }
        return moved;
    }

    public PlacedItem CreateItem(ItemDefinition def, Vec2 center) => new()
    {
        DefinitionId = def.Id,
        Center = center,
        Elevation = DefaultElevation(def),
    };
}
