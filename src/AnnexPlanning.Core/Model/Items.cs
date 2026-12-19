using System.Text.Json.Serialization;
using AnnexPlanning.Core.Geometry;

namespace AnnexPlanning.Core.Model;

/// <summary>A cabinet (or any other box) as listed in Cabinets.json. Width is across the front, Depth front to back.</summary>
public sealed record ItemDefinition(string Id, double Width, double Depth, double Height, string Type = "", MountType Mount = MountType.Floor)
{
    /// <summary>True when the type mentions "corner" (e.g. "corner", "corner sink").</summary>
    public bool IsCorner => Type.Contains("corner", StringComparison.OrdinalIgnoreCase);
    public override string ToString() => $"{Id}  {Width:0.##} × {Depth:0.##} × {Height:0.##}";
}

/// <summary>
/// An item placed in the plan. <see cref="Rotation"/> is 0, 90, 180 or 270 degrees, measured clockwise on screen:
/// at 0 the front faces down the plan (-Y), at 90 it faces left (-X), at 180 up (+Y), at 270 right (+X).
/// </summary>
public sealed class PlacedItem
{
    public string InstanceId { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string DefinitionId { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public int Rotation { get; set; }
    /// <summary>Height of the item's bottom above the floor, in inches.</summary>
    public double Elevation { get; set; }

    [JsonIgnore]
    public Vec2 Center
    {
        get => new(X, Y);
        set { X = value.X; Y = value.Y; }
    }

    public static int NormalizeRotation(int degrees) => ((degrees % 360) + 360) % 360 / 90 * 90;

    [JsonIgnore]
    public bool IsSideways => NormalizeRotation(Rotation) is 90 or 270;

    public Rect2 Footprint(ItemDefinition def) =>
        IsSideways ? Rect2.FromCenter(Center, def.Depth, def.Width) : Rect2.FromCenter(Center, def.Width, def.Depth);

    /// <summary>Unit vector pointing out of the item's front.</summary>
    [JsonIgnore]
    public Vec2 FrontDirection => NormalizeRotation(Rotation) switch
    {
        90 => new Vec2(-1, 0),
        180 => new Vec2(0, 1),
        270 => new Vec2(1, 0),
        _ => new Vec2(0, -1),
    };

    public double Top(ItemDefinition def) => Elevation + def.Height;
}
