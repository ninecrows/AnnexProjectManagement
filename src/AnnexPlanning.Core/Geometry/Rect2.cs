namespace AnnexPlanning.Core.Geometry;

/// <summary>Axis-aligned rectangle in plan coordinates (inches).</summary>
public readonly record struct Rect2(double MinX, double MinY, double MaxX, double MaxY)
{
    public double Width => MaxX - MinX;
    public double Height => MaxY - MinY;
    public Vec2 Center => new((MinX + MaxX) / 2, (MinY + MaxY) / 2);

    public static Rect2 FromCenter(Vec2 center, double width, double height) =>
        new(center.X - width / 2, center.Y - height / 2, center.X + width / 2, center.Y + height / 2);

    public Rect2 Offset(double dx, double dy) => new(MinX + dx, MinY + dy, MaxX + dx, MaxY + dy);

    public Rect2 Inflate(double amount) => new(MinX - amount, MinY - amount, MaxX + amount, MaxY + amount);

    public bool Contains(Vec2 p) => p.X >= MinX && p.X <= MaxX && p.Y >= MinY && p.Y <= MaxY;

    /// <summary>True when the interiors overlap by more than <paramref name="epsilon"/> on both axes.
    /// Rectangles that merely touch do not intersect.</summary>
    public bool Intersects(Rect2 other, double epsilon = 0.01) =>
        Math.Min(MaxX, other.MaxX) - Math.Max(MinX, other.MinX) > epsilon &&
        Math.Min(MaxY, other.MaxY) - Math.Max(MinY, other.MinY) > epsilon;

    public static Rect2 Union(Rect2 a, Rect2 b) =>
        new(Math.Min(a.MinX, b.MinX), Math.Min(a.MinY, b.MinY), Math.Max(a.MaxX, b.MaxX), Math.Max(a.MaxY, b.MaxY));
}
