namespace AnnexPlanning.Core.Model;

/// <summary>
/// A reference from one wall line to a point on another wall, e.g. <c>"F"/T-30"</c>:
/// the point 30" in from the T end of wall F. <see cref="OffsetUnknown"/> is set for <c>-??</c>.
/// </summary>
public sealed record WallRef(string WallName, WallEnd End, double Offset = 0, bool OffsetUnknown = false)
{
    public override string ToString() =>
        $"\"{WallName}\"/{End}" + (OffsetUnknown ? "-??" : Offset != 0 ? $"-{Offset:0.##}\"" : "");
}

/// <summary>One <c>wall</c> line from Walls.txt, before it has been placed on the plan.</summary>
public sealed record WallSpec(
    string Name,
    Orientation? Orientation,
    double Length,
    IReadOnlyList<WallRef> Refs,
    WallDirection? Direction = null,
    int Line = 0);

/// <summary>A position along a wall: <see cref="Distance"/> inches from the given end to the near edge of the opening.
/// A null distance means the file says <c>??</c>; a null end means none was written.</summary>
public sealed record OpeningPositionRef(double? Distance, WallEnd? End);

/// <summary>
/// One <c>door</c> or <c>window</c> line from Walls.txt. For doors, <see cref="Opens"/> is the side the door swings
/// toward (<c>opens up</c>) and <see cref="Hinge"/> the end of the opening it is hinged at (<c>hinge left</c>).
/// </summary>
public sealed record OpeningSpec(
    OpeningKind Kind,
    string WallName,
    IReadOnlyList<OpeningPositionRef> Positions,
    double Width,
    double Height,
    double? SillHeight,
    int Line = 0,
    WallDirection? Opens = null,
    WallEnd? Hinge = null);

/// <summary>The datum: which wall end sits at the plan origin.</summary>
public sealed record DatumRef(string WallName, WallEnd End);

/// <summary>Everything read from Walls.txt.</summary>
public sealed class WallsDocument
{
    public double WallThickness { get; set; } = 4.5;
    public double CeilingHeight { get; set; } = 96;
    public DatumRef? Datum { get; set; }
    public List<WallSpec> Walls { get; } = new();
    public List<OpeningSpec> Openings { get; } = new();
    public List<Diagnostic> Diagnostics { get; } = new();
}
