using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Model;

namespace AnnexPlanning.Core.Editing;

/// <summary>Distances from an item to the nearest wall on each side, in inches (null = no wall that way).</summary>
public readonly record struct Clearances(double? Left, double? Right, double? Down, double? Up);

/// <summary>Checks against the physical walls (their bands, see <see cref="PhysicalWall.Bounds"/>) and other items.</summary>
public static class PlanChecks
{
    private const double Eps = 0.05;

    /// <summary>Items that overlap another item (in plan and in height) or that cut into a wall. Touching is fine.</summary>
    public static HashSet<string> FindConflicts(IReadOnlyList<PlacedItem> items, IReadOnlyDictionary<string, ItemDefinition> defs, IEnumerable<Rect2> walls)
    {
        var bad = new HashSet<string>();
        var wallList = walls.ToList();
        var boxes = items
            .Where(i => defs.ContainsKey(i.DefinitionId))
            .Select(i => (item: i, def: defs[i.DefinitionId], rect: i.Footprint(defs[i.DefinitionId])))
            .ToList();

        for (int a = 0; a < boxes.Count; a++)
        {
            var (ia, da, ra) = boxes[a];
            for (int b = a + 1; b < boxes.Count; b++)
            {
                var (ib, db, rb) = boxes[b];
                bool heightsOverlap = Math.Min(ia.Top(da), ib.Top(db)) - Math.Max(ia.Elevation, ib.Elevation) > Eps;
                if (heightsOverlap && ra.Intersects(rb, Eps)) { bad.Add(ia.InstanceId); bad.Add(ib.InstanceId); }
            }

            if (wallList.Any(w => w.Intersects(ra, Eps))) bad.Add(ia.InstanceId);
        }
        return bad;
    }

    /// <summary>Distance from each side of <paramref name="r"/> to the nearest wall running alongside it.</summary>
    public static Clearances MeasureClearances(Rect2 r, IEnumerable<Rect2> walls)
    {
        double? left = null, right = null, down = null, up = null;
        foreach (var w in walls)
        {
            bool alongsideY = Math.Min(w.MaxY, r.MaxY) - Math.Max(w.MinY, r.MinY) > Eps;
            bool alongsideX = Math.Min(w.MaxX, r.MaxX) - Math.Max(w.MinX, r.MinX) > Eps;
            if (alongsideY && w.MaxX <= r.MinX + Eps) left = Min(left, r.MinX - w.MaxX);
            if (alongsideY && w.MinX >= r.MaxX - Eps) right = Min(right, w.MinX - r.MaxX);
            if (alongsideX && w.MaxY <= r.MinY + Eps) down = Min(down, r.MinY - w.MaxY);
            if (alongsideX && w.MinY >= r.MaxY - Eps) up = Min(up, w.MinY - r.MaxY);
        }
        return new Clearances(Clamp(left), Clamp(right), Clamp(down), Clamp(up));

        static double? Min(double? a, double b) => a is null ? b : Math.Min(a.Value, b);
        static double? Clamp(double? v) => v is null ? null : Math.Max(0, v.Value);
    }
}
