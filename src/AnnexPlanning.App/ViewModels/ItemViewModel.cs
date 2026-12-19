using AnnexPlanning.Core.Editing;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Units;

namespace AnnexPlanning.App.ViewModels;

/// <summary>Editable view of the selected item for the properties panel. Lengths accept 36, 36", 3', 3' 1.5", 15"+21".</summary>
public sealed class ItemViewModel : ObservableObject
{
    private readonly Project _project;
    private readonly Action _changed;

    public ItemViewModel(PlacedItem item, ItemDefinition definition, Project project, Action changed)
    {
        Item = item;
        Definition = definition;
        _project = project;
        _changed = changed;
    }

    public PlacedItem Item { get; }
    public ItemDefinition Definition { get; }

    public string Title => $"Cabinet {Definition.Id}" + (Definition.IsCorner ? " (corner)" : "");
    public string SizeText => $"{Definition.Width:0.##}\" W × {Definition.Depth:0.##}\" D × {Definition.Height:0.##}\" H";
    public string MountText => (Definition.Mount == MountType.Wall ? "Upper (wall mounted)" : "Base (on floor)")
                               + (string.IsNullOrWhiteSpace(Definition.Type) ? "" : $" · {Definition.Type}");

    public string XText
    {
        get => LengthFormatter.Inches(Math.Round(Item.X, 2));
        set { Item.X = LengthParser.Parse(value); Changed(); }
    }

    public string YText
    {
        get => LengthFormatter.Inches(Math.Round(Item.Y, 2));
        set { Item.Y = LengthParser.Parse(value); Changed(); }
    }

    public string ElevationText
    {
        get => LengthFormatter.Inches(Math.Round(Item.Elevation, 2));
        set { Item.Elevation = LengthParser.Parse(value); Changed(); }
    }

    public string TopText => LengthFormatter.FeetInches(Item.Top(Definition)) + $"  (ceiling {LengthFormatter.FeetInches(_project.Plan.CeilingHeight)})";

    public string RotationText => $"{PlacedItem.NormalizeRotation(Item.Rotation)}°  (front faces {FrontName})";

    private string FrontName => PlacedItem.NormalizeRotation(Item.Rotation) switch
    {
        90 => "left",
        180 => "up",
        270 => "right",
        _ => "down",
    };

    public string ClearanceText
    {
        get
        {
            var c = PlanChecks.MeasureClearances(Item.Footprint(Definition), _project.Plan.WallBands);
            static string F(double? v) => v is null ? "—" : LengthFormatter.FeetInches(v.Value);
            return $"Left {F(c.Left)}   Right {F(c.Right)}\nUp {F(c.Up)}   Down {F(c.Down)}";
        }
    }

    public void Rotate(int degrees)
    {
        Item.Rotation = PlacedItem.NormalizeRotation(Item.Rotation + degrees);
        Changed();
    }

    public void SetOnFloor()
    {
        Item.Elevation = 0;
        Changed();
    }

    public void SetTopAtCeiling()
    {
        Item.Elevation = Math.Max(0, _project.Plan.CeilingHeight - Definition.Height);
        Changed();
    }

    private void Changed()
    {
        Refresh();
        _changed();
    }

    /// <summary>Re-reads every property (after the item was dragged on the canvas, for example).</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);
}
