using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Units;

namespace AnnexPlanning.Core.Layout;

/// <summary>
/// Turns the wall lines of Walls.txt into positioned wall faces.
///
/// Walls.txt gives each wall's length and which ends of other walls it touches, but not coordinates.
/// The solver places the datum wall at the origin and then repeatedly places the wall it is most sure about:
/// every candidate position that would make one of the wall's references line up is scored by how many
/// references (in both directions) it satisfies, minus a penalty for crossing through another wall.
/// A wall whose best candidate clearly beats its runner-up is placed first. When nothing is clear-cut,
/// each tied candidate is tried, the rest of the plan is solved greedily, and the candidate that lets the
/// most references line up wins; remaining ties go to the candidate that grows the plan least.
///
/// Measurements in the file ignore wall thickness at the corners and contain small errors, so a
/// reference counts as satisfied within <see cref="Tolerance"/> inches.
/// </summary>
public sealed class WallLayoutSolver
{
    /// <summary>How far apart (inches) two points may be and still count as joined.</summary>
    public double Tolerance { get; init; } = 18.0;

    private readonly record struct Placement(double X, double Y, Orientation Orientation);

    private readonly record struct Score(int Matched, double Residual) : IComparable<Score>
    {
        public int CompareTo(Score other)
        {
            var c = Matched.CompareTo(other.Matched);
            return c != 0 ? c : other.Residual.CompareTo(Residual); // smaller residual is better
        }
    }

    private Dictionary<string, WallSpec> _specs = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _order = new();
    private Dictionary<string, Placement> _placed = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _guesses = new(StringComparer.OrdinalIgnoreCase);
    private string? _datumName;

    public FloorPlan Solve(WallsDocument doc)
    {
        _specs = new(StringComparer.OrdinalIgnoreCase);
        _order = new();
        _placed = new(StringComparer.OrdinalIgnoreCase);
        _guesses = new(StringComparer.OrdinalIgnoreCase);
        _datumName = null;

        var plan = new FloorPlan { WallThickness = doc.WallThickness, CeilingHeight = doc.CeilingHeight };
        const string source = "Walls.txt";

        foreach (var w in doc.Walls)
        {
            if (_specs.TryAdd(w.Name, w)) _order.Add(w.Name);
        }

        foreach (var w in _specs.Values)
        foreach (var r in w.Refs)
        {
            if (!_specs.ContainsKey(r.WallName))
                plan.Diagnostics.Add(new(Severity.Warning, $"Wall \"{w.Name}\" refers to \"{r.WallName}\", which isn't defined.", source, w.Line));
            else if (_specs[r.WallName].Orientation is { } o && !EndValidFor(r.End, o))
                plan.Diagnostics.Add(new(Severity.Warning, $"Wall \"{w.Name}\" refers to the {r.End} end of \"{r.WallName}\", but a {o.ToString().ToLowerInvariant()} wall has no {r.End} end; that reference is ignored.", source, w.Line));
        }

        if (_order.Count == 0) return plan;

        PlaceDatum(doc, plan, source);
        Run(lookahead: true);

        // Anything still unplaced has no chain of references to the datum: lay those walls out in a row below the plan.
        var detached = _order.Where(n => !_placed.ContainsKey(n)).ToList();
        if (detached.Count > 0)
        {
            var bounds = CurrentBounds();
            double x = bounds.MinX, y = bounds.MinY - 48;
            foreach (var n in detached)
            {
                var spec = _specs[n];
                _placed[n] = new Placement(x, y, spec.Orientation ?? Orientation.Horizontal);
                x += (spec.Orientation == Orientation.Vertical ? 0 : spec.Length) + 36;
                plan.Diagnostics.Add(new(Severity.Warning, $"Wall \"{n}\" isn't connected to the datum through any reference; it is shown below the plan.", source, spec.Line));
            }
        }

        // Interior sides of the rough layout, then a least-squares pass that closes up the joints and allows for wall thickness.
        var rough = _order.ToDictionary(n => n, n => ToWall(n, _placed[n].X, _placed[n].Y, _specs[n].Length), StringComparer.OrdinalIgnoreCase);
        var refsByName = _specs.Values.ToDictionary(w => w.Name, w => (IReadOnlyCollection<string>)w.Refs.Select(r => r.WallName).ToList(), StringComparer.OrdinalIgnoreCase);
        WallMerger.AssignInteriorSides(rough.Values.ToList(), refsByName);
        var interior = rough.ToDictionary(kv => kv.Key, kv => kv.Value.InteriorSide, StringComparer.OrdinalIgnoreCase);
        var refined = Refine(doc.WallThickness, interior, plan, source);

        foreach (var n in _order)
        {
            var (line, start, end) = refined[n];
            var o = _placed[n].Orientation;
            var wall = new Wall
            {
                Name = _specs[n].Name,
                Orientation = o,
                Start = o == Orientation.Horizontal ? new Vec2(start, line) : new Vec2(line, start),
                Length = end - start,
                MeasuredLength = _specs[n].Length,
                Thickness = doc.WallThickness,
                IsGuess = _guesses.Contains(n),
                IsDetached = detached.Contains(n),
            };
            plan.Walls.Add(wall);
            if (Math.Abs(wall.Length - wall.MeasuredLength) > 0.5)
                plan.Diagnostics.Add(new(Severity.Info, $"Wall \"{n}\" adjusted to {LengthFormatter.FeetInches(wall.Length)} (measured {LengthFormatter.FeetInches(wall.MeasuredLength)}) so its joints meet.", source, _specs[n].Line));
        }

        ReportUnsatisfied(plan, source);
        foreach (var n in _order.Where(_guesses.Contains))
            plan.Diagnostics.Add(new(Severity.Info, $"Wall \"{n}\" could go more than one way; picked the best fit. Add up/down/left/right after its length to force it.", source, _specs[n].Line));

        WallMerger.AssignInteriorSides(plan.Walls, refsByName);
        plan.PhysicalWalls.AddRange(WallMerger.Merge(plan.Walls, doc.WallThickness, plan.Diagnostics));
        PlaceOpenings(doc, plan, source);
        return plan;
    }

    // ---------------------------------------------------------------- placement search

    private void PlaceDatum(WallsDocument doc, FloorPlan plan, string source)
    {
        var datum = doc.Datum;
        if (datum is null || !_specs.ContainsKey(datum.WallName))
        {
            if (datum is not null)
                plan.Diagnostics.Add(new(Severity.Warning, $"Datum wall \"{datum.WallName}\" isn't defined; using \"{_order[0]}\".", source));
            datum = new DatumRef(_order[0], _specs[_order[0]].Orientation == Orientation.Vertical ? WallEnd.B : WallEnd.L);
        }

        var spec = _specs[datum.WallName];
        _datumName = spec.Name;
        var o = spec.Orientation ?? (datum.End is WallEnd.T or WallEnd.B ? Orientation.Vertical : Orientation.Horizontal);
        bool atEnd = datum.End is WallEnd.R or WallEnd.T;
        _placed[spec.Name] = o == Orientation.Horizontal
            ? new Placement(atEnd ? -spec.Length : 0, 0, o)
            : new Placement(0, atEnd ? -spec.Length : 0, o);
    }

    private sealed record StepChoice(string Wall, Placement Best, List<Placement> Ties);

    private void Run(bool lookahead)
    {
        while (true)
        {
            var step = NextStep();
            if (step is null) return;

            var choice = step.Best;
            if (step.Ties.Count > 1)
            {
                if (lookahead)
                {
                    (int total, double growth)? bestKey = null;
                    int bestCount = 0;
                    foreach (var tie in step.Ties)
                    {
                        var saved = new Dictionary<string, Placement>(_placed, StringComparer.OrdinalIgnoreCase);
                        _placed[step.Wall] = tie;
                        Run(lookahead: false);
                        var total = TotalScore();
                        _placed = saved;
                        var key = (total, -Growth(step.Wall, tie));
                        if (bestKey is null || key.CompareTo(bestKey.Value) > 0) { bestKey = key; choice = tie; bestCount = 1; }
                        else if (key.total == bestKey.Value.total) bestCount++;
                    }
                    if (bestCount > 1) _guesses.Add(step.Wall);
                }
            }
            _placed[step.Wall] = choice;
        }
    }

    /// <summary>Finds the unplaced wall whose best placement is most certain.</summary>
    private StepChoice? NextStep()
    {
        (bool clear, int matched, int margin, double residual)? bestKey = null;
        StepChoice? best = null;

        foreach (var name in _order)
        {
            if (_placed.ContainsKey(name)) continue;

            var scored = Candidates(name)
                .Distinct()
                .Select(c => (c, s: ScoreCandidate(name, c), g: Growth(name, c)))
                .OrderByDescending(t => t.s.Matched)
                .ThenBy(t => t.g)
                .ThenBy(t => t.s.Residual)
                .ToList();
            if (scored.Count == 0) continue;

            var top = scored[0];
            int margin = scored.Count > 1 ? top.s.Matched - scored[1].s.Matched : 99;
            var key = (margin >= 1, top.s.Matched, Math.Min(margin, 2), -Math.Round(top.s.Residual, 1));
            if (bestKey is null || key.CompareTo(bestKey.Value) > 0)
            {
                bestKey = key;
                best = new StepChoice(name, top.c, scored.Where(t => t.s.Matched == top.s.Matched).Select(t => t.c).ToList());
            }
        }
        return best;
    }

    private IEnumerable<Placement> Candidates(string name)
    {
        var spec = _specs[name];
        var orientations = spec.Orientation is { } o ? new[] { o } : new[] { Orientation.Horizontal, Orientation.Vertical };
        var list = new List<Placement>();
        double len = spec.Length;

        // This wall touches a point on a placed wall: one of this wall's ends sits on that point.
        foreach (var r in spec.Refs)
        {
            if (!_placed.ContainsKey(r.WallName)) continue;
            var anchors = r.OffsetUnknown
                ? Ends(r.WallName, _placed[r.WallName]).ToList()
                : PointOn(r.WallName, _placed[r.WallName], r.End, r.Offset) is { } p ? new List<Vec2> { p } : new List<Vec2>();
            foreach (var a in anchors)
            foreach (var ori in orientations)
            {
                list.Add(new Placement(a.X, a.Y, ori));
                list.Add(ori == Orientation.Horizontal ? new Placement(a.X - len, a.Y, ori) : new Placement(a.X, a.Y - len, ori));
            }
        }

        // A placed wall touches this wall's named point with one of its ends.
        foreach (var (otherName, op) in _placed)
        foreach (var r in _specs[otherName].Refs)
        {
            if (!r.WallName.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            double off = r.OffsetUnknown ? 0 : r.Offset;
            foreach (var q in Ends(otherName, op))
            foreach (var ori in orientations)
            {
                switch (ori, r.End)
                {
                    case (Orientation.Horizontal, WallEnd.L): list.Add(new Placement(q.X - off, q.Y, ori)); break;
                    case (Orientation.Horizontal, WallEnd.R): list.Add(new Placement(q.X - len + off, q.Y, ori)); break;
                    case (Orientation.Vertical, WallEnd.B): list.Add(new Placement(q.X, q.Y - off, ori)); break;
                    case (Orientation.Vertical, WallEnd.T): list.Add(new Placement(q.X, q.Y - len + off, ori)); break;
                }
            }
        }

        return list.Where(c => MatchesDirectionHint(spec, c)).Select(Round);
    }

    private static Placement Round(Placement p) => new(Math.Round(p.X, 3), Math.Round(p.Y, 3), p.Orientation);

    private bool MatchesDirectionHint(WallSpec spec, Placement c)
    {
        if (spec.Direction is not { } dir) return true;
        var first = spec.Refs.FirstOrDefault(r => _placed.ContainsKey(r.WallName) && !r.OffsetUnknown);
        if (first is null) return true;
        if (PointOn(first.WallName, _placed[first.WallName], first.End, first.Offset) is not { } anchor) return true;

        var ends = Ends(spec.Name, c).ToArray();
        var (from, to) = Vec2.Distance(ends[0], anchor) <= Vec2.Distance(ends[1], anchor) ? (ends[0], ends[1]) : (ends[1], ends[0]);
        var d = to - from;
        return dir switch
        {
            WallDirection.Right => d.X > 0,
            WallDirection.Left => d.X < 0,
            WallDirection.Up => d.Y > 0,
            WallDirection.Down => d.Y < 0,
            _ => true,
        };
    }

    private Score ScoreCandidate(string name, Placement c)
    {
        int matched = -2 * Crossings(name, c) - 2 * Folds(name, c);
        double residual = 0;

        foreach (var r in _specs[name].Refs)
        {
            if (!_placed.TryGetValue(r.WallName, out var op)) continue;
            if (RefDistance(name, c, r, op) is not { } d) continue;
            if (d <= Tolerance) { matched++; residual += d; } else matched--;
        }

        foreach (var (otherName, op) in _placed)
        foreach (var r in _specs[otherName].Refs)
        {
            if (!r.WallName.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            if (RefDistance(otherName, op, r, c) is not { } d) continue;
            if (d <= Tolerance) { matched++; residual += d; } else matched--;
        }

        return new Score(matched, residual);
    }

    /// <summary>How far wall <paramref name="from"/> (at <paramref name="fromPlacement"/>) is from satisfying reference <paramref name="r"/>
    /// to a wall at <paramref name="targetPlacement"/>; null when the reference can't be evaluated.</summary>
    private double? RefDistance(string from, Placement fromPlacement, WallRef r, Placement targetPlacement)
    {
        var fromEnds = Ends(from, fromPlacement).ToArray();
        if (r.OffsetUnknown)
        {
            var t = Ends(r.WallName, targetPlacement).ToArray();
            return fromEnds.Min(e => DistanceToSegment(e, t[0], t[1]));
        }
        if (PointOn(r.WallName, targetPlacement, r.End, r.Offset) is not { } q) return null;
        return fromEnds.Min(e => Vec2.Distance(e, q));
    }

    private int TotalScore()
    {
        int total = 0;
        foreach (var (name, p) in _placed)
        {
            total -= Crossings(name, p);
            foreach (var r in _specs[name].Refs)
            {
                if (!_placed.TryGetValue(r.WallName, out var op)) continue;
                if (RefDistance(name, p, r, op) is not { } d) continue;
                total += d <= Tolerance ? 1 : -1;
            }
        }
        return total;
    }

    /// <summary>
    /// Number of end-to-end references (wall to the plain end of a parallel wall) that this placement satisfies by
    /// lying back over that wall instead of carrying on past its end, like S2 folding back over S1.
    /// </summary>
    private int Folds(string name, Placement c)
    {
        int k = 0;
        foreach (var r in _specs[name].Refs)
            if (_placed.TryGetValue(r.WallName, out var xp) && FoldsBack(name, c, r.WallName, xp, r)) k++;
        foreach (var (other, op) in _placed)
        foreach (var r in _specs[other].Refs)
            if (r.WallName.Equals(name, StringComparison.OrdinalIgnoreCase) && FoldsBack(other, op, name, c, r)) k++;
        return k;
    }

    private bool FoldsBack(string a, Placement ap, string b, Placement bp, WallRef r)
    {
        if (ap.Orientation != bp.Orientation || r.Offset != 0 || r.OffsetUnknown) return false;
        var ea = Ends(a, ap).ToArray();
        var eb = Ends(b, bp).ToArray();
        bool h = ap.Orientation == Orientation.Horizontal;
        double Across(Vec2 v) => h ? v.Y : v.X;
        double Along(Vec2 v) => h ? v.X : v.Y;
        if (Math.Abs(Across(ea[0]) - Across(eb[0])) > Tolerance) return false;
        double overlap = Math.Min(Along(ea[1]), Along(eb[1])) - Math.Max(Along(ea[0]), Along(eb[0]));
        return overlap > Tolerance;
    }

    /// <summary>Number of placed walls this one would pass straight through (away from both walls' ends).</summary>
    private int Crossings(string name, Placement c)
    {
        int n = 0;
        var a = Ends(name, c).ToArray();
        foreach (var (otherName, op) in _placed)
        {
            if (otherName.Equals(name, StringComparison.OrdinalIgnoreCase) || op.Orientation == c.Orientation) continue;
            var b = Ends(otherName, op).ToArray();
            var (h, v) = c.Orientation == Orientation.Horizontal ? (a, b) : (b, a);
            double y = h[0].Y, x = v[0].X;
            if (h[0].X + Tolerance < x && x < h[1].X - Tolerance && v[0].Y + Tolerance < y && y < v[1].Y - Tolerance) n++;
        }
        return n;
    }

    private double Growth(string name, Placement c)
    {
        var before = CurrentBounds();
        var after = before;
        foreach (var e in Ends(name, c)) after = Rect2.Union(after, new Rect2(e.X, e.Y, e.X, e.Y));
        return Math.Round(after.Width * after.Height - before.Width * before.Height, 1);
    }

    private Rect2 CurrentBounds()
    {
        Rect2? r = null;
        foreach (var (n, p) in _placed)
        foreach (var e in Ends(n, p))
        {
            var pt = new Rect2(e.X, e.Y, e.X, e.Y);
            r = r is null ? pt : Rect2.Union(r.Value, pt);
        }
        return r ?? new Rect2(0, 0, 0, 0);
    }

    // ---------------------------------------------------------------- refinement

    private Wall ToWall(string n, double x, double y, double length) => new()
    {
        Name = _specs[n].Name,
        Orientation = _placed[n].Orientation,
        Start = new Vec2(x, y),
        Length = length,
    };

    /// <summary>Weight of a joint relative to a wall length when closing up the plan.</summary>
    private const double JointWeight = 10;

    /// <summary>
    /// Least-squares adjustment of the rough layout. Each wall has three unknowns: its line (Y for horizontal walls,
    /// X for vertical), and the positions of its two ends along that line. Equations:
    ///  - every joint the rough layout satisfied closely (within wall thickness + 2") holds exactly, except that a
    ///    wall running through to the far side of another wall stops one wall thickness short of it, and two faces of
    ///    one wall (rooms on opposite sides) sit one thickness apart;
    ///  - each wall keeps its measured length (weaker, so small measuring errors are spread over the lengths);
    ///  - the datum wall stays put.
    /// Loose joints (bigger gaps) are left out so one doubtful reference can't drag the plan around.
    /// </summary>
    private Dictionary<string, (double Line, double Start, double End)> Refine(double t, Dictionary<string, int> interior, FloorPlan plan, string source)
    {
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _order.Count; i++) index[_order[i]] = i;
        int nVars = 3 * _order.Count;
        var m = new double[nVars, nVars];
        var rhs = new double[nVars];

        void Eq((int v, double c)[] terms, double b, double w)
        {
            foreach (var (vi, ci) in terms)
            {
                foreach (var (vj, cj) in terms) m[vi, vj] += w * ci * cj;
                rhs[vi] += w * ci * b;
            }
        }

        int Var(string n, int k) => 3 * index[n] + k;               // k: 0 line, 1 start, 2 end
        bool IsH(string n) => _placed[n].Orientation == Orientation.Horizontal;
        // The unknown for coordinate `axis` (0 = x, 1 = y) of wall n's end (endKey 1 = start, 2 = end).
        int EndCoord(string n, int endKey, int axis) => (IsH(n) ? axis == 0 : axis == 1) ? Var(n, endKey) : Var(n, 0);
        int AlongAxis(string n) => IsH(n) ? 0 : 1;

        foreach (var n in _order)
        {
            var spec = _specs[n];
            var p = _placed[n];
            var fe = Ends(n, p).ToArray();
            foreach (var r in spec.Refs)
            {
                if (!_placed.TryGetValue(r.WallName, out var xp)) continue;
                if (RefDistance(n, p, r, xp) is not { } d) continue;
                var x = r.WallName;

                if (r.OffsetUnknown)
                {
                    if (d > t + 2) continue;
                    var te = Ends(x, xp).ToArray();
                    int ei = DistanceToSegment(fe[0], te[0], te[1]) <= DistanceToSegment(fe[1], te[0], te[1]) ? 1 : 2;
                    int across = IsH(x) ? 1 : 0;
                    Eq(new[] { (EndCoord(n, ei, across), 1.0), (Var(x, 0), -1.0) }, 0, JointWeight);
                    continue;
                }

                if (d > t + 2) continue;
                if (PointOn(x, xp, r.End, r.Offset) is not { } q) continue;

                int endKey = Vec2.Distance(fe[0], q) <= Vec2.Distance(fe[1], q) ? 1 : 2;
                var e = endKey == 1 ? fe[0] : fe[1];
                var other = endKey == 1 ? fe[1] : fe[0];
                int wa = AlongAxis(n);
                double Along(Vec2 v) => wa == 0 ? v.X : v.Y;
                int dir = Math.Sign(Along(other) - Along(e));
                var shift = new double[2];

                if (_placed[n].Orientation != xp.Orientation)
                {
                    // Runs off this wall to its outside: it really stops on the far side of the wall.
                    int sx = interior.GetValueOrDefault(x);
                    if (sx != 0 && dir == -sx) shift[wa] = dir * t;
                }
                else
                {
                    int sw = interior.GetValueOrDefault(n), sx = interior.GetValueOrDefault(x);
                    if (sw != 0 && sx != 0 && sw == -sx) shift[1 - wa] = -sx * t;   // two faces of one wall

                    // End to end along a line, through a wall that crosses it at the joint.
                    foreach (var c in _order)
                    {
                        if (c.Equals(n, StringComparison.OrdinalIgnoreCase) || c.Equals(x, StringComparison.OrdinalIgnoreCase)) continue;
                        if (_placed[c].Orientation == _placed[n].Orientation) continue;
                        int sc = interior.GetValueOrDefault(c);
                        if (sc == 0) continue;
                        var ce = Ends(c, _placed[c]).ToArray();
                        if (DistanceToSegment(q, ce[0], ce[1]) > 2) continue;
                        if (dir == -sc) shift[wa] = dir * t;
                        break;
                    }
                }

                // The referenced point on x, per coordinate: (unknown, constant).
                bool xStart = r.End is WallEnd.L or WallEnd.B;
                int xAlongVar = Var(x, xStart ? 1 : 2);
                double xAlongConst = xStart ? r.Offset : -r.Offset;
                for (int axis = 0; axis < 2; axis++)
                {
                    bool alongX = IsH(x) ? axis == 0 : axis == 1;
                    int xv = alongX ? xAlongVar : Var(x, 0);
                    double xc = alongX ? xAlongConst : 0;
                    Eq(new[] { (EndCoord(n, endKey, axis), 1.0), (xv, -1.0) }, xc + shift[axis], JointWeight);
                }
            }

            Eq(new[] { (Var(n, 2), 1.0), (Var(n, 1), -1.0) }, spec.Length, 1);

            // A whisper of pull toward the rough layout keeps the system solvable for walls nothing else pins down.
            var (line0, start0) = IsH(n) ? (p.Y, p.X) : (p.X, p.Y);
            Eq(new[] { (Var(n, 0), 1.0) }, line0, 1e-6);
            Eq(new[] { (Var(n, 1), 1.0) }, start0, 1e-6);
            Eq(new[] { (Var(n, 2), 1.0) }, start0 + spec.Length, 1e-6);
        }

        // The datum stays exactly where it is.
        var datum = _datumName ?? _order[0];
        var dp = _placed[datum];
        Eq(new[] { (Var(datum, 0), 1.0) }, IsH(datum) ? dp.Y : dp.X, 1e6);
        Eq(new[] { (Var(datum, 1), 1.0) }, IsH(datum) ? dp.X : dp.Y, 1e6);

        var sol = SolveLinear(m, rhs);
        var result = new Dictionary<string, (double, double, double)>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in _order)
        {
            var p = _placed[n];
            var (line0, start0) = IsH(n) ? (p.Y, p.X) : (p.X, p.Y);
            double line = sol?[Var(n, 0)] ?? line0, start = sol?[Var(n, 1)] ?? start0, end = sol?[Var(n, 2)] ?? start0 + _specs[n].Length;
            if (double.IsNaN(line) || double.IsNaN(start) || double.IsNaN(end) || end - start < 1)
                (line, start, end) = (line0, start0, start0 + _specs[n].Length);
            result[n] = (Math.Round(line, 3), Math.Round(start, 3), Math.Round(end, 3));
        }
        if (sol is null)
            plan.Diagnostics.Add(new(Severity.Warning, "Couldn't close up the plan's joints; showing the rough layout.", source));
        return result;
    }

    /// <summary>Gaussian elimination with partial pivoting. Returns null if the system is singular.</summary>
    internal static double[]? SolveLinear(double[,] a, double[] b)
    {
        int n = b.Length;
        var m = (double[,])a.Clone();
        var x = (double[])b.Clone();
        for (int col = 0; col < n; col++)
        {
            int pivot = col;
            for (int r = col + 1; r < n; r++) if (Math.Abs(m[r, col]) > Math.Abs(m[pivot, col])) pivot = r;
            if (Math.Abs(m[pivot, col]) < 1e-12) return null;
            if (pivot != col)
            {
                for (int c = 0; c < n; c++) (m[col, c], m[pivot, c]) = (m[pivot, c], m[col, c]);
                (x[col], x[pivot]) = (x[pivot], x[col]);
            }
            for (int r = col + 1; r < n; r++)
            {
                double f = m[r, col] / m[col, col];
                if (f == 0) continue;
                for (int c = col; c < n; c++) m[r, c] -= f * m[col, c];
                x[r] -= f * x[col];
            }
        }
        for (int r = n - 1; r >= 0; r--)
        {
            double sum = x[r];
            for (int c = r + 1; c < n; c++) sum -= m[r, c] * x[c];
            x[r] = sum / m[r, r];
        }
        return x;
    }

    // ---------------------------------------------------------------- geometry helpers

    private IEnumerable<Vec2> Ends(string name, Placement p)
    {
        var len = _specs[name].Length;
        yield return new Vec2(p.X, p.Y);
        yield return p.Orientation == Orientation.Horizontal ? new Vec2(p.X + len, p.Y) : new Vec2(p.X, p.Y + len);
    }

    private Vec2? PointOn(string name, Placement p, WallEnd end, double offset)
    {
        var len = _specs[name].Length;
        return (p.Orientation, end) switch
        {
            (Orientation.Horizontal, WallEnd.L) => new Vec2(p.X + offset, p.Y),
            (Orientation.Horizontal, WallEnd.R) => new Vec2(p.X + len - offset, p.Y),
            (Orientation.Vertical, WallEnd.B) => new Vec2(p.X, p.Y + offset),
            (Orientation.Vertical, WallEnd.T) => new Vec2(p.X, p.Y + len - offset),
            _ => null,
        };
    }

    internal static bool EndValidFor(WallEnd end, Orientation o) =>
        o == Orientation.Horizontal ? end is WallEnd.L or WallEnd.R : end is WallEnd.T or WallEnd.B;

    internal static double DistanceToSegment(Vec2 p, Vec2 a, Vec2 b)
    {
        var ab = b - a;
        var lenSq = ab.X * ab.X + ab.Y * ab.Y;
        if (lenSq < 1e-9) return Vec2.Distance(p, a);
        var t = Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / lenSq, 0, 1);
        return Vec2.Distance(p, a + ab * t);
    }

    // ---------------------------------------------------------------- post-processing

    private void ReportUnsatisfied(FloorPlan plan, string source)
    {
        foreach (var name in _order)
        foreach (var r in _specs[name].Refs)
        {
            if (!_placed.TryGetValue(r.WallName, out var op)) continue;
            if (RefDistance(name, _placed[name], r, op) is not { } d) continue;
            if (d > Tolerance)
                plan.Diagnostics.Add(new(Severity.Warning, $"Wall \"{name}\" should touch {r} but ends up {LengthFormatter.FeetInches(d)} away. Check the measurements.", source, _specs[name].Line));
            else if (d > plan.WallThickness + 2 && !r.OffsetUnknown)
                plan.Diagnostics.Add(new(Severity.Info, $"Wall \"{name}\" is {LengthFormatter.Inches(Math.Round(d, 1))} from {r}: close enough to place it, too far to trust for lining things up, so that joint was left open.", source, _specs[name].Line));
        }
    }

    private static void PlaceOpenings(WallsDocument doc, FloorPlan plan, string source)
    {
        foreach (var o in doc.Openings)
        {
            var wall = plan.FindWall(o.WallName);
            if (wall is null)
            {
                plan.Diagnostics.Add(new(Severity.Warning, $"{o.Kind} refers to wall \"{o.WallName}\", which isn't defined.", source, o.Line));
                continue;
            }

            var offsets = new List<double>();
            bool known = true;
            foreach (var p in o.Positions)
            {
                if (p.Distance is null) { known = false; continue; }
                var end = p.End ?? (wall.Orientation == Orientation.Horizontal ? WallEnd.L : WallEnd.B);
                if (!EndValidFor(end, wall.Orientation))
                {
                    plan.Diagnostics.Add(new(Severity.Warning, $"{o.Kind} in \"{wall.Name}\" is measured from {end}, which a {wall.Orientation.ToString().ToLowerInvariant()} wall doesn't have; measured from the start instead.", source, o.Line));
                    end = wall.Orientation == Orientation.Horizontal ? WallEnd.L : WallEnd.B;
                }
                offsets.Add(end is WallEnd.L or WallEnd.B ? p.Distance.Value : wall.Length - p.Distance.Value - o.Width);
            }

            double offset;
            if (offsets.Count == 0)
            {
                offset = (wall.Length - o.Width) / 2;
                plan.Diagnostics.Add(new(Severity.Info, $"{o.Kind} in \"{wall.Name}\" has no measured position yet; shown centred.", source, o.Line));
                known = false;
            }
            else
            {
                offset = offsets[0];
                known = true;
                if (offsets.Any(x => Math.Abs(x - offset) > 2))
                    plan.Diagnostics.Add(new(Severity.Warning, $"{o.Kind} in \"{wall.Name}\" has positions that disagree ({string.Join(", ", offsets.Select(x => LengthFormatter.FeetInches(x)))} from the start); using the first.", source, o.Line));
            }

            if (offset < -0.5 || offset + o.Width > wall.Length + 0.5)
                plan.Diagnostics.Add(new(Severity.Warning, $"{o.Kind} in \"{wall.Name}\" runs past the end of the wall.", source, o.Line));

            int swing = 0;
            if (o.Kind == OpeningKind.Door && o.Opens is { } dir)
            {
                swing = (wall.Orientation, dir) switch
                {
                    (Orientation.Horizontal, WallDirection.Up) => 1,
                    (Orientation.Horizontal, WallDirection.Down) => -1,
                    (Orientation.Vertical, WallDirection.Right) => 1,
                    (Orientation.Vertical, WallDirection.Left) => -1,
                    _ => 0,
                };
                if (swing == 0)
                    plan.Diagnostics.Add(new(Severity.Warning, $"Door in \"{wall.Name}\" opens {dir.ToString().ToLowerInvariant()}, along a {wall.Orientation.ToString().ToLowerInvariant()} wall; it needs {(wall.Orientation == Orientation.Horizontal ? "up or down" : "left or right")}. Drawn opening into the room.", source, o.Line));
            }

            bool hingeAtEnd = false;
            if (o.Kind == OpeningKind.Door && o.Hinge is { } h)
            {
                if (EndValidFor(h, wall.Orientation))
                    hingeAtEnd = h is WallEnd.R or WallEnd.T;
                else
                    plan.Diagnostics.Add(new(Severity.Warning, $"Door in \"{wall.Name}\" is hinged {h}, but a {wall.Orientation.ToString().ToLowerInvariant()} wall's ends are {(wall.Orientation == Orientation.Horizontal ? "left and right" : "top and bottom")}. Drawn hinged at the {(wall.Orientation == Orientation.Horizontal ? "left" : "bottom")}.", source, o.Line));
            }

            plan.Openings.Add(new Opening
            {
                Kind = o.Kind,
                Wall = wall,
                Offset = offset,
                Width = o.Width,
                Height = o.Height,
                SillHeight = o.SillHeight,
                PositionKnown = known,
                SwingSign = swing,
                HingeAtEnd = hingeAtEnd,
                Opens = o.Opens,
                Hinge = o.Hinge,
                Line = o.Line,
            });
        }
    }
}
