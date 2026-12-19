using System.Text.Json.Serialization;
using AnnexPlanning.Core.Geometry;

namespace AnnexPlanning.Core.Model;

/// <summary>
/// Where someone stands and which way they look, for the eye-level view.
/// <see cref="Heading"/> is in degrees clockwise from plan north (+Y): 0 looks up the plan, 90 looks right.
/// </summary>
public sealed class ViewMarker
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Heading { get; set; }
    /// <summary>Eye height above the floor, inches.</summary>
    public double EyeHeight { get; set; } = 63;
    /// <summary>Horizontal field of view, degrees.</summary>
    public double FieldOfView { get; set; } = 70;

    [JsonIgnore]
    public Vec2 Position
    {
        get => new(X, Y);
        set { X = value.X; Y = value.Y; }
    }

    /// <summary>Unit vector in the direction of <see cref="Heading"/>.</summary>
    [JsonIgnore]
    public Vec2 Direction
    {
        get
        {
            var r = Heading * Math.PI / 180;
            return new Vec2(Math.Sin(r), Math.Cos(r));
        }
    }

    public static double NormalizeHeading(double degrees) => ((degrees % 360) + 360) % 360;

    /// <summary>Heading that points along the plan vector (dx, dy).</summary>
    public static double HeadingOf(double dx, double dy) => NormalizeHeading(Math.Atan2(dx, dy) * 180 / Math.PI);
}
