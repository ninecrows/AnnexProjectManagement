using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Model;

namespace AnnexPlanning.Core.Layout;

/// <summary>
/// Turns measured wall faces into physical walls.
///
/// Walls.txt measures each room face to face, so where two rooms meet their faces land on (or very near) the same
/// line. Parallel faces closer than the wall thickness that run alongside each other are merged into one
/// <see cref="PhysicalWall"/>. Its band sits between the faces when they are apart; when they coincide, the first
/// face listed keeps its measured position and the wall's thickness goes on the other side.
/// Band ends are then extended just far enough to meet the walls they run into, so corners fill in without
/// stubs poking through into the next room.
/// </summary>
public static class WallMerger
{
    /// <summary>How close two wall ends must be to count as the same corner when working out which side a room is on.</summary>
    public const double CornerTolerance = 2.0;

    /// <summary>
    /// Sets each face's <see cref="Wall.InteriorSide"/> from the walls meeting it at its two corners: a wall that
    /// meets this one at a corner runs off into the room. When rooms on both sides cancel out (a wall measured from
    /// one room only, such as a partition), only the corner walls this face's own line refers to are counted, since
    /// those are the walls of the room it was measured from. A face that is still undecided gets 0.
    /// </summary>
    public static void AssignInteriorSides(IReadOnlyList<Wall> walls, IReadOnlyDictionary<string, IReadOnlyCollection<string>>? refsByName = null)
    {
        foreach (var w in walls)
        {
            int all = 0, own = 0;
            var myRefs = refsByName is not null && refsByName.TryGetValue(w.Name, out var r) ? r : null;
            foreach (var v in walls)
            {
                if (ReferenceEquals(v, w) || v.Orientation == w.Orientation) continue;
                Vec2? touching = null, other = null;
                if (NearEnd(v.Start, w)) { touching = v.Start; other = v.End; }
                else if (NearEnd(v.End, w)) { touching = v.End; other = v.Start; }
                if (touching is null || other is null) continue;
                var d = other.Value - touching.Value;
                int sign = w.Orientation == Orientation.Horizontal ? Math.Sign(d.Y) : Math.Sign(d.X);
                all += sign;
                if (myRefs is not null && myRefs.Contains(v.Name, StringComparer.OrdinalIgnoreCase)) own += sign;
            }
            w.InteriorSide = all != 0 ? Math.Sign(all) : Math.Sign(own);
        }

        static bool NearEnd(Vec2 p, Wall w) =>
            Vec2.Distance(p, w.Start) <= CornerTolerance || Vec2.Distance(p, w.End) <= CornerTolerance;
    }

    public static List<PhysicalWall> Merge(IReadOnlyList<Wall> walls, double thickness, List<Diagnostic>? diagnostics = null)
    {
        double t = thickness;

        // Group overlapping parallel faces (union-find over the face list).
        var parent = Enumerable.Range(0, walls.Count).ToArray();
        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }

        for (int i = 0; i < walls.Count; i++)
        for (int j = i + 1; j < walls.Count; j++)
        {
            var a = walls[i]; var b = walls[j];
            if (a.Orientation != b.Orientation) continue;
            if (Math.Abs(a.LinePosition - b.LinePosition) > t + 0.5) continue;
            var overlap = Math.Min(a.AlongStart + a.Length, b.AlongStart + b.Length) - Math.Max(a.AlongStart, b.AlongStart);
            if (overlap <= 1) continue;
            int ri = Find(i), rj = Find(j);
            if (ri != rj) parent[Math.Max(ri, rj)] = Math.Min(ri, rj);
        }

        var groups = Enumerable.Range(0, walls.Count)
            .GroupBy(Find)
            .OrderBy(g => g.Key)
            .Select(g => g.Select(i => walls[i]).ToList())
            .ToList();

        // Bands across each wall, before extending the ends.
        var bands = new List<(List<Wall> faces, Orientation o, double lo, double hi, double a, double b)>();
        foreach (var faces in groups)
        {
            var (lo, hi) = BandAcross(faces, t);
            double a = faces.Min(f => f.AlongStart), b = faces.Max(f => f.AlongStart + f.Length);
            bands.Add((faces, faces[0].Orientation, lo, hi, a, b));

            if (faces.Count > 1 && diagnostics is not null)
                diagnostics.Add(new(Severity.Info, $"Walls {string.Join(", ", faces.Select(f => $"\"{f.Name}\""))} overlap and are drawn as one wall.", "Walls.txt"));
        }

        // Extend each end only as far as the far side of the walls it runs into.
        var result = new List<PhysicalWall>();
        foreach (var p in bands)
        {
            double Extension(double end, int side)
            {
                double best = 0;
                foreach (var q in bands)
                {
                    if (q.o == p.o) continue;
                    if (!(q.a - t - 1 <= p.hi && p.lo <= q.b + t + 1)) continue;   // this wall's band lies alongside q
                    if (!(q.lo - t - 1 <= end && end <= q.hi + t + 1)) continue;   // and this end reaches q
                    var far = side > 0 ? q.hi : q.lo;
                    best = Math.Max(best, (far - end) * side);
                }
                return Math.Min(best, 2 * t);
            }

            var wall = new PhysicalWall
            {
                Faces = p.faces,
                Orientation = p.o,
                Low = p.lo,
                High = p.hi,
                SpanStart = p.a - Extension(p.a, -1),
                SpanEnd = p.b + Extension(p.b, +1),
            };
            foreach (var f in p.faces) f.Physical = wall;
            result.Add(wall);
        }
        return result;
    }

    /// <summary>
    /// The band across a group of faces. Faces with the room on the + side form its High edge; faces with the room
    /// on the − side its Low edge. When those leave no room for a wall, the first face keeps its position and the
    /// wall's thickness goes on its far side.
    /// </summary>
    internal static (double lo, double hi) BandAcross(IReadOnlyList<Wall> faces, double t)
    {
        var roomAbove = faces.Where(f => f.InteriorSide > 0).Select(f => f.LinePosition).ToList();
        var roomBelow = faces.Where(f => f.InteriorSide < 0).Select(f => f.LinePosition).ToList();
        double? hi = roomAbove.Count > 0 ? roomAbove.Min() : null;
        double? lo = roomBelow.Count > 0 ? roomBelow.Max() : null;

        if (hi is not null && lo is not null && hi.Value - lo.Value >= 1) return (lo.Value, hi.Value);

        var first = faces[0];
        var p0 = first.LinePosition;
        return first.InteriorSide switch
        {
            > 0 => (p0 - t, p0),
            < 0 => (p0, p0 + t),
            _ when hi is not null => (hi.Value - t, hi.Value),
            _ when lo is not null => (lo.Value, lo.Value + t),
            _ => (p0 - t / 2, p0 + t / 2),
        };
    }
}
