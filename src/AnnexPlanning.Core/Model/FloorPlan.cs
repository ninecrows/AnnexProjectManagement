using AnnexPlanning.Core.Geometry;

namespace AnnexPlanning.Core.Model;

/// <summary>
/// A wall face placed on the plan. Each line of Walls.txt describes the interior face of a room, so
/// <see cref="Start"/>-<see cref="End"/> is the surface that cabinets sit against.
/// <see cref="InteriorSide"/> is +1 when the room is on the +Y side (horizontal) or +X side (vertical),
/// -1 for the opposite side, and 0 when it could not be worked out (the wall is then drawn centred).
/// </summary>
public sealed class Wall
{
    public required string Name { get; init; }
    public required Orientation Orientation { get; init; }
    /// <summary>The L end (horizontal) or B end (vertical).</summary>
    public required Vec2 Start { get; init; }
    /// <summary>Length after the plan's joints were closed up (see <see cref="MeasuredLength"/> for the file's value).</summary>
    public required double Length { get; init; }
    /// <summary>The length written in Walls.txt. 0 when not set (e.g. walls built in code), meaning same as <see cref="Length"/>.</summary>
    public double MeasuredLength { get => _measured == 0 ? Length : _measured; init => _measured = value; }
    private readonly double _measured;
    public double Thickness { get; init; }
    public int InteriorSide { get; set; }
    /// <summary>True when the solver had to choose between equally good placements.</summary>
    public bool IsGuess { get; set; }
    /// <summary>True when no reference tied this wall to the rest of the plan.</summary>
    public bool IsDetached { get; set; }
    /// <summary>The physical wall this face belongs to (set once the plan is solved).</summary>
    public PhysicalWall? Physical { get; set; }

    /// <summary>Position of the face across the wall: Y for horizontal walls, X for vertical.</summary>
    public double LinePosition => Orientation == Orientation.Horizontal ? Start.Y : Start.X;
    /// <summary>Start of the face along the wall: X for horizontal walls, Y for vertical.</summary>
    public double AlongStart => Orientation == Orientation.Horizontal ? Start.X : Start.Y;

    public Vec2 End => Orientation == Orientation.Horizontal ? new(Start.X + Length, Start.Y) : new(Start.X, Start.Y + Length);

    /// <summary>Unit vector along the wall, from Start to End.</summary>
    public Vec2 Direction => Orientation == Orientation.Horizontal ? new(1, 0) : new(0, 1);

    /// <summary>Unit normal pointing to +Y (horizontal) or +X (vertical).</summary>
    public Vec2 Normal => Orientation == Orientation.Horizontal ? new(0, 1) : new(1, 0);

    public Vec2 PointAt(double distanceFromStart) => Start + Direction * distanceFromStart;

    public Rect2 Bounds => new(Math.Min(Start.X, End.X), Math.Min(Start.Y, End.Y), Math.Max(Start.X, End.X), Math.Max(Start.Y, End.Y));

    public override string ToString() => $"{Name} {Orientation} {Start}→{End}";
}

/// <summary>A door or window placed on a wall.</summary>
public sealed class Opening
{
    public required OpeningKind Kind { get; init; }
    public required Wall Wall { get; init; }
    /// <summary>Distance from the wall's Start to the near edge of the opening.</summary>
    public required double Offset { get; init; }
    public required double Width { get; init; }
    public required double Height { get; init; }
    public double? SillHeight { get; init; }
    /// <summary>False when Walls.txt gave <c>??</c> for the position; the opening is then centred on its wall.</summary>
    public bool PositionKnown { get; init; } = true;
    /// <summary>Doors: which way the leaf swings, along the wall's <see cref="Wall.Normal"/> (+1 or -1).
    /// 0 = not given, so it swings into the room of the face it was measured on.</summary>
    public int SwingSign { get; init; }
    /// <summary>Doors: hinged at the end of the opening nearer the wall's End (R or T) rather than its Start (L or B).</summary>
    public bool HingeAtEnd { get; init; }
    /// <summary>The swing written in Walls.txt (null = not given).</summary>
    public WallDirection? Opens { get; init; }
    /// <summary>The hinge side written in Walls.txt (null = not given).</summary>
    public WallEnd? Hinge { get; init; }
    /// <summary>Line number in Walls.txt (1-based), so an edit can rewrite just that line.</summary>
    public int Line { get; init; }

    /// <summary>Distance from the wall's End (R or T) to the far edge of the opening.</summary>
    public double OffsetFromEnd => Wall.Length - Offset - Width;

    public Vec2 StartPoint => Wall.PointAt(Offset);
    public Vec2 EndPoint => Wall.PointAt(Offset + Width);
}

/// <summary>The solved plan: wall faces and openings in inches, with the datum at the origin.</summary>
public sealed class FloorPlan
{
    public double WallThickness { get; init; }
    public double CeilingHeight { get; init; }
    /// <summary>Wall faces as measured, one per wall line in Walls.txt.</summary>
    public List<Wall> Walls { get; } = new();
    /// <summary>The faces merged into real walls with thickness: what is drawn, snapped to and collided with.</summary>
    public List<PhysicalWall> PhysicalWalls { get; } = new();
    public List<Opening> Openings { get; } = new();
    public List<Diagnostic> Diagnostics { get; } = new();

    /// <summary>The physical wall bands, for snapping and collision checks.</summary>
    public IEnumerable<Rect2> WallBands => PhysicalWalls.Select(p => p.Bounds);

    public Wall? FindWall(string name) => Walls.FirstOrDefault(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase));

    public Rect2 Bounds
    {
        get
        {
            if (Walls.Count == 0) return new Rect2(0, 0, 120, 120);
            var r = Walls[0].Bounds;
            foreach (var w in Walls) r = Rect2.Union(r, w.Bounds);
            return r.Inflate(WallThickness);
        }
    }
}
