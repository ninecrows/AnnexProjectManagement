namespace AnnexPlanning.Core.Geometry;

/// <summary>A 2D point or vector in plan coordinates. Units are inches; +X is right, +Y is up (north).</summary>
public readonly record struct Vec2(double X, double Y)
{
    public static readonly Vec2 Zero = new(0, 0);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator *(Vec2 a, double s) => new(a.X * s, a.Y * s);

    public double Length => Math.Sqrt(X * X + Y * Y);

    public static double Distance(Vec2 a, Vec2 b) => (a - b).Length;

    public override string ToString() => $"({X:0.##}, {Y:0.##})";
}
