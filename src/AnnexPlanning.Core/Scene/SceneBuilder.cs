using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Model;

namespace AnnexPlanning.Core.Scene;

public enum SceneKind { Floor, Ceiling, Wall, WindowGlass, BaseCabinet, UpperCabinet, CabinetFront }

/// <summary>An axis-aligned box in plan coordinates (inches): X/Y as on the plan, Z = height above the floor.</summary>
public readonly record struct Box3(double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ, SceneKind Kind)
{
    public bool IsEmpty => MaxX - MinX < 0.01 || MaxY - MinY < 0.01 || MaxZ - MinZ < 0.01;
}

/// <summary>
/// Turns a project into simple boxes for a 3D view: floor and ceiling slabs, walls (full height except where doors
/// and windows cut through them), window glass, and cabinets with a front panel. No WPF here, so it can be tested;
/// the app turns the boxes into meshes.
/// </summary>
public static class SceneBuilder
{
    /// <summary>Used when a window line has no ^ sill height.</summary>
    public const double DefaultSillHeight = 36;
    /// <summary>Base items below this elevation are floor items; at or above, wall-hung.</summary>
    public const double WallItemElevation = Project.WallItemElevation;

    public static List<Box3> Build(Project project)
    {
        var plan = project.Plan;
        double ceiling = plan.CeilingHeight;
        var boxes = new List<Box3>();

        var b = plan.Bounds.Inflate(24);
        boxes.Add(new Box3(b.MinX, b.MinY, -1, b.MaxX, b.MaxY, 0, SceneKind.Floor));
        boxes.Add(new Box3(b.MinX, b.MinY, ceiling, b.MaxX, b.MaxY, ceiling + 1, SceneKind.Ceiling));

        foreach (var pw in plan.PhysicalWalls)
            boxes.AddRange(WallBoxes(pw, plan.Openings.Where(o => ReferenceEquals(o.Wall.Physical, pw)), ceiling));

        foreach (var item in project.Items)
        {
            if (!project.DefinitionsById.TryGetValue(item.DefinitionId, out var def)) continue;
            boxes.AddRange(ItemBoxes(item, def));
        }

        return boxes.Where(x => !x.IsEmpty).ToList();
    }

    /// <summary>
    /// One wall split around its openings: full height between openings; below a window's sill and above every
    /// opening's head; a thin pane of glass in each window.
    /// </summary>
    public static IEnumerable<Box3> WallBoxes(PhysicalWall pw, IEnumerable<Opening> openings, double ceiling)
    {
        Box3 Piece(double from, double to, double z0, double z1, SceneKind kind = SceneKind.Wall, double inset = 0) =>
            pw.Orientation == Orientation.Horizontal
                ? new Box3(from, pw.Low + inset, z0, to, pw.High - inset, z1, kind)
                : new Box3(pw.Low + inset, from, z0, pw.High - inset, to, z1, kind);

        var cuts = openings
            .Select(o =>
            {
                double from = o.Wall.AlongStart + o.Offset;
                double bottom = o.Kind == OpeningKind.Door ? 0 : o.SillHeight ?? DefaultSillHeight;
                double top = Math.Min(ceiling, bottom + o.Height);
                return (from: Math.Max(from, pw.SpanStart), to: Math.Min(from + o.Width, pw.SpanEnd), bottom, top, o.Kind);
            })
            .Where(c => c.to > c.from)
            .OrderBy(c => c.from)
            .ToList();

        double cursor = pw.SpanStart;
        foreach (var c in cuts)
        {
            double from = Math.Max(c.from, cursor);
            if (c.to <= from) continue;
            if (from > cursor) yield return Piece(cursor, from, 0, ceiling);
            if (c.bottom > 0) yield return Piece(from, c.to, 0, c.bottom);
            if (c.top < ceiling) yield return Piece(from, c.to, c.top, ceiling);
            if (c.Kind == OpeningKind.Window)
            {
                double inset = Math.Max(0, (pw.High - pw.Low) / 2 - 0.25);
                yield return Piece(from, c.to, c.bottom, c.top, SceneKind.WindowGlass, inset);
            }
            cursor = c.to;
        }
        if (cursor < pw.SpanEnd) yield return Piece(cursor, pw.SpanEnd, 0, ceiling);
    }

    /// <summary>A cabinet body plus a slightly proud front panel (base cabinets get a 4" toe kick under it).</summary>
    public static IEnumerable<Box3> ItemBoxes(PlacedItem item, ItemDefinition def)
    {
        var fp = item.Footprint(def);
        bool upper = item.Elevation >= WallItemElevation;
        double z0 = item.Elevation, z1 = item.Top(def);
        yield return new Box3(fp.MinX, fp.MinY, z0, fp.MaxX, fp.MaxY, z1, upper ? SceneKind.UpperCabinet : SceneKind.BaseCabinet);

        const double panel = 0.75, margin = 0.25;
        double fz0 = upper ? z0 + margin : z0 + Math.Min(4, def.Height / 4);
        double fz1 = z1 - margin;
        var f = item.FrontDirection;
        Rect2 front = f.Y < 0 ? new Rect2(fp.MinX + margin, fp.MinY - panel, fp.MaxX - margin, fp.MinY)
            : f.Y > 0 ? new Rect2(fp.MinX + margin, fp.MaxY, fp.MaxX - margin, fp.MaxY + panel)
            : f.X < 0 ? new Rect2(fp.MinX - panel, fp.MinY + margin, fp.MinX, fp.MaxY - margin)
            : new Rect2(fp.MaxX, fp.MinY + margin, fp.MaxX + panel, fp.MaxY - margin);
        if (fz1 > fz0) yield return new Box3(front.MinX, front.MinY, fz0, front.MaxX, front.MaxY, fz1, SceneKind.CabinetFront);
    }
}
