using AnnexPlanning.Core.Geometry;

namespace AnnexPlanning.Core.Model;

/// <summary>
/// A real wall with thickness: one or more <see cref="Wall"/> faces that overlap (for example a bath's bottom face
/// and the closet's top face on the other side of it) merged into a single band.
/// <see cref="Low"/>–<see cref="High"/> is the band across the wall (Y for horizontal walls, X for vertical);
/// <see cref="SpanStart"/>–<see cref="SpanEnd"/> runs along it, extended where needed to fill corners.
/// </summary>
public sealed class PhysicalWall
{
    public required IReadOnlyList<Wall> Faces { get; init; }
    public required Orientation Orientation { get; init; }
    public required double Low { get; init; }
    public required double High { get; init; }
    public required double SpanStart { get; init; }
    public required double SpanEnd { get; init; }

    public Wall Primary => Faces[0];
    public string Name => string.Join(" / ", Faces.Select(f => f.Name));
    public double Thickness => High - Low;

    public Rect2 Bounds => Orientation == Orientation.Horizontal
        ? new Rect2(SpanStart, Low, SpanEnd, High)
        : new Rect2(Low, SpanStart, High, SpanEnd);

    /// <summary>The piece of the band between two positions along the wall (X for horizontal walls, Y for vertical).</summary>
    public Rect2 Slice(double from, double to) => Orientation == Orientation.Horizontal
        ? new Rect2(Math.Min(from, to), Low, Math.Max(from, to), High)
        : new Rect2(Low, Math.Min(from, to), High, Math.Max(from, to));

    /// <summary>The band edge that faces the room of <paramref name="face"/> (its interior side; +1 when unknown).</summary>
    public double RoomEdge(Wall face) => (face.InteriorSide == 0 ? 1 : face.InteriorSide) > 0 ? High : Low;

    public override string ToString() => $"{Name} {Orientation} band {Low:0.##}–{High:0.##} span {SpanStart:0.##}–{SpanEnd:0.##}";
}
