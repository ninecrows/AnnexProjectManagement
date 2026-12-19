using AnnexPlanning.Core.Geometry;

namespace AnnexPlanning.Core.Editing;

/// <summary>The outcome of snapping: the adjusted rectangle, plus the X and/or Y lines it snapped to (for drawing guides).</summary>
public readonly record struct SnapResult(Rect2 Footprint, double? GuideX, double? GuideY);

/// <summary>
/// Snaps a moving rectangle to the edges of nearby rectangles: physical wall bands and other items alike.
/// X and Y are snapped independently: the nearest edge within <c>threshold</c> on each axis wins.
/// That gives both butting (my left edge to your right edge, or to a wall's face) and alignment (my front to your front).
/// An edge only counts if it runs alongside the item, i.e. its span overlaps the item's span on the other axis.
/// </summary>
public static class SnapEngine
{
    private readonly record struct Target(double Value, double SpanMin, double SpanMax);

    public static SnapResult Snap(Rect2 moving, IEnumerable<Rect2> targets, double threshold)
    {
        var xTargets = new List<Target>();
        var yTargets = new List<Target>();
        foreach (var r in targets)
        {
            xTargets.Add(new Target(r.MinX, r.MinY, r.MaxY));
            xTargets.Add(new Target(r.MaxX, r.MinY, r.MaxY));
            yTargets.Add(new Target(r.MinY, r.MinX, r.MaxX));
            yTargets.Add(new Target(r.MaxY, r.MinX, r.MaxX));
        }

        var dx = Best(moving.MinX, moving.MaxX, moving.MinY - threshold, moving.MaxY + threshold, xTargets, threshold);
        var dy = Best(moving.MinY, moving.MaxY, moving.MinX - threshold, moving.MaxX + threshold, yTargets, threshold);

        var snapped = moving.Offset(dx?.delta ?? 0, dy?.delta ?? 0);
        return new SnapResult(snapped, dx?.line, dy?.line);
    }

    private static (double delta, double line)? Best(double edgeMin, double edgeMax, double spanMin, double spanMax, List<Target> targets, double threshold)
    {
        (double delta, double line)? best = null;
        foreach (var t in targets)
        {
            if (t.SpanMax < spanMin || t.SpanMin > spanMax) continue;
            foreach (var edge in new[] { edgeMin, edgeMax })
            {
                var delta = t.Value - edge;
                if (Math.Abs(delta) <= threshold && (best is null || Math.Abs(delta) < Math.Abs(best.Value.delta)))
                    best = (delta, t.Value);
            }
        }
        return best;
    }
}
