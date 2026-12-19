using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AnnexPlanning.Core.Editing;
using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Units;

namespace AnnexPlanning.App.Controls;

/// <summary>
/// Top-down plan editor. Draws walls, openings and items with a DrawingContext (no child elements) and handles
/// selection, dragging with snapping, panning and zooming.
///
/// Mouse: left-drag an item to move it (hold Alt to move without snapping); left-drag empty space, or drag with the
/// right or middle button, to pan; wheel to zoom at the cursor. Keys: arrows nudge ½" (Shift: 6"), Esc cancels a drag,
/// F zooms to fit. Rotate/delete keys are bound to commands in MainWindow.xaml.
///
/// Plan coordinates are inches with +Y up; the screen has +Y down, so Y is flipped in <see cref="ToScreen"/>.
/// </summary>
public sealed class PlanCanvas : FrameworkElement
{
    // ------------------------------------------------------------------ dependency properties

    public static readonly DependencyProperty ProjectProperty = DependencyProperty.Register(
        nameof(Project), typeof(Project), typeof(PlanCanvas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((PlanCanvas)d).OnProjectChanged()));

    public static readonly DependencyProperty SelectedItemProperty = DependencyProperty.Register(
        nameof(SelectedItem), typeof(PlacedItem), typeof(PlanCanvas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
        nameof(Revision), typeof(int), typeof(PlanCanvas),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((PlanCanvas)d).RecomputeConflicts()));

    public static readonly DependencyProperty ViewMarkerProperty = DependencyProperty.Register(
        nameof(ViewMarker), typeof(ViewMarker), typeof(PlanCanvas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty IsPlacingViewProperty = DependencyProperty.Register(
        nameof(IsPlacingView), typeof(bool), typeof(PlanCanvas),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((PlanCanvas)d).UpdateCursor()));

    public static readonly DependencyProperty ShowFloorItemsProperty = RegisterFlag(nameof(ShowFloorItems), true);
    public static readonly DependencyProperty ShowWallItemsProperty = RegisterFlag(nameof(ShowWallItems), true);
    public static readonly DependencyProperty SnapEnabledProperty = RegisterFlag(nameof(SnapEnabled), true);
    public static readonly DependencyProperty ShowWallNamesProperty = RegisterFlag(nameof(ShowWallNames), true);

    private static DependencyProperty RegisterFlag(string name, bool value) =>
        DependencyProperty.Register(name, typeof(bool), typeof(PlanCanvas), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));

    public Project? Project { get => (Project?)GetValue(ProjectProperty); set => SetValue(ProjectProperty, value); }
    public PlacedItem? SelectedItem { get => (PlacedItem?)GetValue(SelectedItemProperty); set => SetValue(SelectedItemProperty, value); }
    public int Revision { get => (int)GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }
    /// <summary>The eye-level view marker (null until one is placed).</summary>
    public ViewMarker? ViewMarker { get => (ViewMarker?)GetValue(ViewMarkerProperty); set => SetValue(ViewMarkerProperty, value); }
    /// <summary>While true, the next click-and-drag places the view marker: click where you stand, drag toward where you look.</summary>
    public bool IsPlacingView { get => (bool)GetValue(IsPlacingViewProperty); set => SetValue(IsPlacingViewProperty, value); }
    public bool ShowFloorItems { get => (bool)GetValue(ShowFloorItemsProperty); set => SetValue(ShowFloorItemsProperty, value); }
    public bool ShowWallItems { get => (bool)GetValue(ShowWallItemsProperty); set => SetValue(ShowWallItemsProperty, value); }
    public bool SnapEnabled { get => (bool)GetValue(SnapEnabledProperty); set => SetValue(SnapEnabledProperty, value); }
    public bool ShowWallNames { get => (bool)GetValue(ShowWallNamesProperty); set => SetValue(ShowWallNamesProperty, value); }

    /// <summary>Raised after the canvas itself moved an item (drag or nudge).</summary>
    public event EventHandler? ItemsEdited;

    /// <summary>Raised when the user right-clicks an item (without dragging); the item is already selected.</summary>
    public event EventHandler<PlacedItem>? ItemContextMenuRequested;

    /// <summary>Raised when the user double-clicks an item.</summary>
    public event EventHandler<PlacedItem>? ItemPropertiesRequested;

    /// <summary>Raised when the user right-clicks a door or window (without dragging).</summary>
    public event EventHandler<Opening>? OpeningContextMenuRequested;

    /// <summary>Raised when the user double-clicks a door or window.</summary>
    public event EventHandler<Opening>? OpeningPropertiesRequested;

    /// <summary>Raised after the canvas moved or turned the view marker.</summary>
    public event EventHandler? ViewEdited;

    /// <summary>Raised with the plan position under the mouse.</summary>
    public event EventHandler<Vec2>? CursorMoved;

    // ------------------------------------------------------------------ view state

    private const double SnapPixels = 10;
    /// <summary>Items whose bottom is at least this high are treated as wall-hung for display and layer toggles.</summary>
    private const double WallItemElevation = Project.WallItemElevation;

    private double _scale = 2;            // screen pixels per inch
    private Point _origin = new(40, 400); // screen position of plan (0,0)
    private bool _needsFit = true;

    private enum DragMode { None, Item, Pan, ViewMove, ViewAim }
    private DragMode _drag;
    private Point _lastMouse;
    private Vec2 _grabOffset;
    private Vec2 _dragStartCenter;
    private Point _rightDownAt;
    private bool _rightMoved;
    private double? _guideX, _guideY;
    private HashSet<string> _conflicts = new();

    public PlanCanvas()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        SizeChanged += (_, _) => { if (_needsFit) ZoomToFit(); };
    }

    private Point ToScreen(Vec2 p) => new(_origin.X + p.X * _scale, _origin.Y - p.Y * _scale);
    private Vec2 ToPlan(Point p) => new((p.X - _origin.X) / _scale, (_origin.Y - p.Y) / _scale);

    /// <summary>The plan position at the middle of the control.</summary>
    public Vec2 ViewCenter => ToPlan(new Point(ActualWidth / 2, ActualHeight / 2));

    public void ZoomToFit()
    {
        if (Project is null || ActualWidth < 10 || ActualHeight < 10) return;
        var b = Project.Plan.Bounds;
        foreach (var (item, def) in VisibleItems(includeHidden: true)) b = Rect2.Union(b, item.Footprint(def));
        b = b.Inflate(24);
        _scale = Math.Min(ActualWidth / b.Width, ActualHeight / b.Height);
        _origin = new Point(
            ActualWidth / 2 - (b.MinX + b.Width / 2) * _scale,
            ActualHeight / 2 + (b.MinY + b.Height / 2) * _scale);
        _needsFit = false;
        InvalidateVisual();
    }

    private void UpdateCursor() => Cursor = IsPlacingView ? Cursors.Cross : null;

    private void OnProjectChanged()
    {
        _needsFit = true;
        _drag = DragMode.None;
        RecomputeConflicts();
        ZoomToFit();
    }

    private void RecomputeConflicts()
    {
        _conflicts = Project is null
            ? new HashSet<string>()
            : PlanChecks.FindConflicts(Project.Items, Project.DefinitionsById, Project.Plan.WallBands);
    }

    private bool IsWallItem(PlacedItem item) => item.Elevation >= WallItemElevation;

    /// <summary>Items in drawing order: floor items first, then wall items on top.</summary>
    private IEnumerable<(PlacedItem item, ItemDefinition def)> VisibleItems(bool includeHidden = false)
    {
        if (Project is null) yield break;
        var defs = Project.DefinitionsById;
        foreach (var wallLayer in new[] { false, true })
        foreach (var item in Project.Items)
        {
            if (!defs.TryGetValue(item.DefinitionId, out var def) || IsWallItem(item) != wallLayer) continue;
            if (!includeHidden && (wallLayer ? !ShowWallItems : !ShowFloorItems)) continue;
            yield return (item, def);
        }
    }

    // ------------------------------------------------------------------ rendering

    private static readonly Brush Background = Freeze(new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xF7)));
    private static readonly Pen GridPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xEC, 0xEC, 0xE6)), 1));
    private static readonly Pen GridPenMajor = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xDC, 0xDC, 0xD4)), 1));
    private static readonly Brush WallFill = Freeze(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x96)));
    private static readonly Pen WallOutlinePen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x30)), 2.5));
    private static readonly Pen GuessWallPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xD9, 0x82, 0x1E)), 2) { DashStyle = DashStyles.Dash });
    private static readonly Pen DoorPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x8A, 0x60, 0x35)), 1));
    private static readonly Pen SwingPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x8A, 0x60, 0x35)), 0.8) { DashStyle = DashStyles.Dot });
    private static readonly Brush WindowFill = Freeze(new SolidColorBrush(Color.FromRgb(0xCF, 0xE6, 0xF7)));
    private static readonly Pen WindowPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x3C, 0x7F, 0xB8)), 1));
    private static readonly Pen UnknownOpeningPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xD9, 0x82, 0x1E)), 1.5) { DashStyle = DashStyles.Dash });
    private static readonly Brush FloorItemFill = Freeze(new SolidColorBrush(Color.FromRgb(0xF2, 0xE2, 0xC4)));
    private static readonly Pen FloorItemPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x8B, 0x6B, 0x3E)), 1));
    private static readonly Brush WallItemFill = Freeze(new SolidColorBrush(Color.FromArgb(0x70, 0x82, 0xB4, 0xDC)));
    private static readonly Pen WallItemPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x2E, 0x5E, 0x8C)), 1) { DashStyle = DashStyles.Dash });
    private static readonly Pen FrontPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x40, 0x30, 0x20)), 3));
    private static readonly Pen SelectedPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xF0, 0x8A, 0x00)), 2.5));
    private static readonly Pen ConflictPen = Freeze(new Pen(Brushes.Red, 2));
    private static readonly Pen GuidePen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0xD0, 0x20, 0xB0)), 1) { DashStyle = DashStyles.Dash });
    private static readonly Brush LabelBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)));
    private static readonly Typeface LabelFace = new("Segoe UI");

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (Project is null)
        {
            DrawText(dc, "No project loaded", new Point(ActualWidth / 2, ActualHeight / 2), 16, LabelBrush, center: true);
            return;
        }

        DrawGrid(dc);
        DrawWalls(dc, Project.Plan);
        foreach (var o in Project.Plan.Openings) DrawOpening(dc, o);
        foreach (var w in Project.Plan.Walls.Where(x => x.IsGuess || x.IsDetached))
            dc.DrawLine(GuessWallPen, ToScreen(w.Start), ToScreen(w.End));
        if (ShowWallNames) foreach (var w in Project.Plan.Walls) DrawWallLabel(dc, w);
        foreach (var (item, def) in VisibleItems()) DrawItem(dc, item, def);
        if (ViewMarker is { } vm) DrawViewMarker(dc, vm);

        if (_drag == DragMode.Item)
        {
            if (_guideX is { } gx) dc.DrawLine(GuidePen, new Point(ToScreen(new Vec2(gx, 0)).X, 0), new Point(ToScreen(new Vec2(gx, 0)).X, ActualHeight));
            if (_guideY is { } gy) dc.DrawLine(GuidePen, new Point(0, ToScreen(new Vec2(0, gy)).Y), new Point(ActualWidth, ToScreen(new Vec2(0, gy)).Y));
        }

        DrawScaleBar(dc);
    }

    private void DrawGrid(DrawingContext dc)
    {
        double step = 12; // one foot
        if (step * _scale < 6) step = 60;
        if (step * _scale < 6) return;

        var topLeft = ToPlan(new Point(0, 0));
        var bottomRight = ToPlan(new Point(ActualWidth, ActualHeight));
        for (double x = Math.Floor(topLeft.X / step) * step; x <= bottomRight.X; x += step)
        {
            var sx = ToScreen(new Vec2(x, 0)).X;
            dc.DrawLine(Math.Abs(x % 60) < 0.01 ? GridPenMajor : GridPen, new Point(sx, 0), new Point(sx, ActualHeight));
        }
        for (double y = Math.Floor(bottomRight.Y / step) * step; y <= topLeft.Y; y += step)
        {
            var sy = ToScreen(new Vec2(0, y)).Y;
            dc.DrawLine(Math.Abs(y % 60) < 0.01 ? GridPenMajor : GridPen, new Point(0, sy), new Point(ActualWidth, sy));
        }
    }

    private Rect ToScreen(Rect2 r)
    {
        var a = ToScreen(new Vec2(r.MinX, r.MaxY));
        var b = ToScreen(new Vec2(r.MaxX, r.MinY));
        return new Rect(a, b);
    }

    /// <summary>
    /// Physical walls: outlines first, then fills on top, so where bands overlap at corners and junctions the
    /// inner outlines are covered and the walls read as one continuous shape.
    /// </summary>
    private void DrawWalls(DrawingContext dc, FloorPlan plan)
    {
        foreach (var pw in plan.PhysicalWalls) dc.DrawRectangle(null, WallOutlinePen, ToScreen(pw.Bounds));
        foreach (var pw in plan.PhysicalWalls) dc.DrawRectangle(WallFill, null, ToScreen(pw.Bounds));
    }

    private void DrawOpening(DrawingContext dc, Opening o)
    {
        var w = o.Wall;
        var pw = w.Physical;
        if (pw is null) return;

        double from = w.AlongStart + o.Offset, to = from + o.Width;
        var rect = ToScreen(pw.Slice(from, to));

        // Cut the opening through the whole wall, with jamb lines at each end.
        dc.DrawRectangle(Background, null, rect);
        var jambPen = o.Kind == OpeningKind.Window ? WindowPen : DoorPen;
        if (w.Orientation == Orientation.Horizontal)
        {
            dc.DrawLine(jambPen, rect.TopLeft, rect.BottomLeft);
            dc.DrawLine(jambPen, rect.TopRight, rect.BottomRight);
        }
        else
        {
            dc.DrawLine(jambPen, rect.TopLeft, rect.TopRight);
            dc.DrawLine(jambPen, rect.BottomLeft, rect.BottomRight);
        }

        if (o.Kind == OpeningKind.Window)
        {
            dc.DrawRectangle(WindowFill, WindowPen, rect);
            double mid = (pw.Low + pw.High) / 2;
            var a = w.Orientation == Orientation.Horizontal ? new Vec2(from, mid) : new Vec2(mid, from);
            var b = w.Orientation == Orientation.Horizontal ? new Vec2(to, mid) : new Vec2(mid, to);
            dc.DrawLine(WindowPen, ToScreen(a), ToScreen(b));
        }
        else
        {
            // Door leaf and swing: toward the side Walls.txt says it opens (else into the room of the face it was
            // measured on), hinged at the end it names (else the opening's L or B end).
            int inwardSign = o.SwingSign != 0 ? o.SwingSign : w.InteriorSide == 0 ? 1 : w.InteriorSide;
            double edge = inwardSign > 0 ? pw.High : pw.Low;
            Vec2 At(double along) => w.Orientation == Orientation.Horizontal ? new Vec2(along, edge) : new Vec2(edge, along);
            var hinge = At(o.HingeAtEnd ? to : from);
            var closed = At(o.HingeAtEnd ? from : to);
            var leafEnd = hinge + w.Normal * (inwardSign * o.Width);
            dc.DrawLine(DoorPen, ToScreen(hinge), ToScreen(leafEnd));
            dc.DrawGeometry(null, SwingPen, SwingArc(hinge, leafEnd, closed, o.Width));
        }
        if (!o.PositionKnown) dc.DrawRectangle(null, UnknownOpeningPen, rect);
    }

    /// <summary>Quarter-circle centred on the hinge from the open leaf's tip to the closed position.</summary>
    private Geometry SwingArc(Vec2 hinge, Vec2 leafEnd, Vec2 closedEnd, double radius)
    {
        var h = ToScreen(hinge); var a = ToScreen(leafEnd); var b = ToScreen(closedEnd);
        // Screen Y points down, so a positive cross product is a clockwise turn from a to b around h.
        double cross = (a.X - h.X) * (b.Y - h.Y) - (a.Y - h.Y) * (b.X - h.X);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(a, false, false);
            var r = radius * _scale;
            c.ArcTo(b, new Size(r, r), 0, false, cross > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    private void DrawWallLabel(DrawingContext dc, Wall w)
    {
        int inwardSign = w.InteriorSide == 0 ? 1 : w.InteriorSide;
        double along = w.AlongStart + w.Length / 2;
        double edge = w.Physical?.RoomEdge(w) ?? w.LinePosition;
        var mid = w.Orientation == Orientation.Horizontal ? new Vec2(along, edge) : new Vec2(edge, along);
        var p = ToScreen(mid + w.Normal * (inwardSign * (9 / _scale)));
        var text = w.Name + (w.IsGuess ? "?" : "") + "  " + LengthFormatter.FeetInches(w.MeasuredLength)
                   + (Math.Abs(w.Length - w.MeasuredLength) > 0.5 ? $" → {LengthFormatter.FeetInches(w.Length)}" : "");
        DrawText(dc, text, p, 11, w.IsGuess || w.IsDetached ? Brushes.DarkOrange : LabelBrush, center: true);
    }

    private void DrawItem(DrawingContext dc, PlacedItem item, ItemDefinition def)
    {
        var fp = item.Footprint(def);
        var rect = ToScreen(fp);
        bool wall = IsWallItem(item);
        dc.DrawRectangle(wall ? WallItemFill : FloorItemFill, wall ? WallItemPen : FloorItemPen, rect);

        // Front edge.
        var f = item.FrontDirection;
        var (a, b) = f.Y < 0 ? (new Vec2(fp.MinX, fp.MinY), new Vec2(fp.MaxX, fp.MinY))
            : f.Y > 0 ? (new Vec2(fp.MinX, fp.MaxY), new Vec2(fp.MaxX, fp.MaxY))
            : f.X < 0 ? (new Vec2(fp.MinX, fp.MinY), new Vec2(fp.MinX, fp.MaxY))
            : (new Vec2(fp.MaxX, fp.MinY), new Vec2(fp.MaxX, fp.MaxY));
        dc.DrawLine(FrontPen, ToScreen(a), ToScreen(b));

        if (def.IsCorner)
        {
            // A corner cabinet's back corner is opposite its front; mark it with a diagonal.
            dc.DrawLine(FloorItemPen, rect.TopLeft, rect.BottomRight);
        }

        if (_conflicts.Contains(item.InstanceId)) dc.DrawRectangle(null, ConflictPen, rect);
        if (ReferenceEquals(item, SelectedItem)) dc.DrawRectangle(null, SelectedPen, rect);

        double fontSize = Math.Clamp(Math.Min(rect.Width, rect.Height) / 3, 8, 14);
        DrawText(dc, def.Id, new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2), fontSize, Brushes.Black, center: true);
    }

    private const double MarkerRadius = 8;
    private const double MarkerArrow = 34;
    private static readonly Brush MarkerFill = Freeze(new SolidColorBrush(Color.FromRgb(0x7A, 0x3E, 0xC8)));
    private static readonly Brush MarkerWedge = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0x7A, 0x3E, 0xC8)));
    private static readonly Pen MarkerPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x7A, 0x3E, 0xC8)), 2.5));

    /// <summary>Screen direction (Y down) for a heading.</summary>
    private static Vector ScreenDir(double heading)
    {
        var r = heading * Math.PI / 180;
        return new Vector(Math.Sin(r), -Math.Cos(r));
    }

    private Point ArrowTip(ViewMarker m) => ToScreen(m.Position) + ScreenDir(m.Heading) * MarkerArrow;

    private void DrawViewMarker(DrawingContext dc, ViewMarker m)
    {
        var c = ToScreen(m.Position);

        // Field-of-view wedge.
        var wedge = new StreamGeometry();
        using (var g = wedge.Open())
        {
            const double reach = 90;
            g.BeginFigure(c, true, true);
            g.LineTo(c + ScreenDir(m.Heading - m.FieldOfView / 2) * reach, false, false);
            g.ArcTo(c + ScreenDir(m.Heading + m.FieldOfView / 2) * reach, new Size(reach, reach), 0, m.FieldOfView > 180, SweepDirection.Clockwise, false, false);
        }
        wedge.Freeze();
        dc.DrawGeometry(MarkerWedge, null, wedge);

        // Arrow.
        var tip = ArrowTip(m);
        var dir = ScreenDir(m.Heading);
        var side = new Vector(-dir.Y, dir.X);
        dc.DrawLine(MarkerPen, c, tip);
        var head = new StreamGeometry();
        using (var g = head.Open())
        {
            g.BeginFigure(tip + dir * 4, true, true);
            g.LineTo(tip - dir * 8 + side * 6, false, false);
            g.LineTo(tip - dir * 8 - side * 6, false, false);
        }
        head.Freeze();
        dc.DrawGeometry(MarkerFill, null, head);

        dc.DrawEllipse(MarkerFill, new Pen(Brushes.White, 1.5), c, MarkerRadius, MarkerRadius);
    }

    private void DrawScaleBar(DrawingContext dc)
    {
        double feet = 1;
        foreach (var f in new double[] { 1, 2, 5, 10, 20 }) { feet = f; if (f * 12 * _scale >= 60) break; }
        double px = feet * 12 * _scale;
        var start = new Point(12, ActualHeight - 16);
        var pen = new Pen(Brushes.Black, 2);
        dc.DrawLine(pen, start, new Point(start.X + px, start.Y));
        dc.DrawLine(pen, new Point(start.X, start.Y - 4), new Point(start.X, start.Y + 4));
        dc.DrawLine(pen, new Point(start.X + px, start.Y - 4), new Point(start.X + px, start.Y + 4));
        DrawText(dc, $"{feet}'", new Point(start.X + px + 6, start.Y - 8), 11, Brushes.Black, center: false);
    }

    private void DrawText(DrawingContext dc, string text, Point at, double size, Brush brush, bool center)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var p = center ? new Point(at.X - ft.Width / 2, at.Y - ft.Height / 2) : at;
        dc.DrawText(ft, p);
    }

    // ------------------------------------------------------------------ input

    private (PlacedItem item, ItemDefinition def)? HitTest(Point screen)
    {
        var p = ToPlan(screen);
        foreach (var (item, def) in VisibleItems().Reverse())
            if (item.Footprint(def).Contains(p)) return (item, def);
        return null;
    }

    /// <summary>The door or window drawn under a screen point (a few pixels of slack so thin walls are easy to hit).</summary>
    private Opening? HitTestOpening(Point screen)
    {
        if (Project is null) return null;
        foreach (var o in Project.Plan.Openings)
        {
            if (o.Wall.Physical is not { } pw) continue;
            double from = o.Wall.AlongStart + o.Offset;
            var r = ToScreen(pw.Slice(from, from + o.Width));
            r.Inflate(4, 4);
            if (r.Contains(screen)) return o;
        }
        return null;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        _lastMouse = e.GetPosition(this);

        if (e.ChangedButton == MouseButton.Left && IsPlacingView)
        {
            var p = ToPlan(_lastMouse);
            var heading = ViewMarker?.Heading ?? 0;
            var eye = ViewMarker?.EyeHeight ?? 63;
            var fov = ViewMarker?.FieldOfView ?? 70;
            ViewMarker = new ViewMarker { X = p.X, Y = p.Y, Heading = heading, EyeHeight = eye, FieldOfView = fov };
            _drag = DragMode.ViewAim;
            ViewEdited?.Invoke(this, EventArgs.Empty);
        }
        else if (e.ChangedButton == MouseButton.Left && ViewMarker is { } marker && (_lastMouse - ArrowTip(marker)).Length <= 9)
        {
            _drag = DragMode.ViewAim;
        }
        else if (e.ChangedButton == MouseButton.Left && ViewMarker is { } marker2 && (_lastMouse - ToScreen(marker2.Position)).Length <= MarkerRadius + 3)
        {
            _drag = DragMode.ViewMove;
            _grabOffset = ToPlan(_lastMouse) - marker2.Position;
        }
        else if (e.ChangedButton == MouseButton.Left)
        {
            var hit = HitTest(_lastMouse);
            if (hit is { } dbl && e.ClickCount == 2)
            {
                SelectedItem = dbl.item;
                e.Handled = true;
                InvalidateVisual();
                ItemPropertiesRequested?.Invoke(this, dbl.item);
                return;
            }
            if (hit is null && e.ClickCount == 2 && HitTestOpening(_lastMouse) is { } opening)
            {
                e.Handled = true;
                OpeningPropertiesRequested?.Invoke(this, opening);
                return;
            }
            if (hit is { } h)
            {
                SelectedItem = h.item;
                _drag = DragMode.Item;
                _dragStartCenter = h.item.Center;
                _grabOffset = ToPlan(_lastMouse) - h.item.Center;
            }
            else
            {
                SelectedItem = null;
                _drag = DragMode.Pan;
            }
        }
        else if (e.ChangedButton is MouseButton.Right or MouseButton.Middle)
        {
            _drag = DragMode.Pan;
            _rightDownAt = _lastMouse;
            _rightMoved = false;
        }

        if (_drag != DragMode.None) CaptureMouse();
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pos = e.GetPosition(this);
        CursorMoved?.Invoke(this, ToPlan(pos));

        switch (_drag)
        {
            case DragMode.Pan:
                if ((pos - _rightDownAt).Length > 4) _rightMoved = true;
                _origin = new Point(_origin.X + pos.X - _lastMouse.X, _origin.Y + pos.Y - _lastMouse.Y);
                InvalidateVisual();
                break;

            case DragMode.ViewMove when ViewMarker is { } m:
                m.Position = ToPlan(pos) - _grabOffset;
                ViewEdited?.Invoke(this, EventArgs.Empty);
                InvalidateVisual();
                break;

            case DragMode.ViewAim when ViewMarker is { } m:
                var from = ToScreen(m.Position);
                var v = pos - from;
                if (v.Length > 6)
                {
                    m.Heading = Core.Model.ViewMarker.HeadingOf(v.X, -v.Y);
                    ViewEdited?.Invoke(this, EventArgs.Empty);
                    InvalidateVisual();
                }
                break;

            case DragMode.Item when SelectedItem is { } item && Project is not null
                                    && Project.DefinitionsById.TryGetValue(item.DefinitionId, out var def):
                item.Center = ToPlan(pos) - _grabOffset;
                _guideX = _guideY = null;
                bool snap = SnapEnabled && (Keyboard.Modifiers & ModifierKeys.Alt) == 0;
                if (snap) ApplySnap(item, def);
                RecomputeConflicts();
                ItemsEdited?.Invoke(this, EventArgs.Empty);
                InvalidateVisual();
                break;
        }
        _lastMouse = pos;
    }

    private void ApplySnap(PlacedItem item, ItemDefinition def)
    {
        if (Project is null) return;
        var footprint = item.Footprint(def);
        var others = VisibleItems()
            .Where(t => !ReferenceEquals(t.item, item))
            .Select(t => t.item.Footprint(t.def));
        var result = SnapEngine.Snap(footprint, Project.Plan.WallBands.Concat(others), SnapPixels / _scale);
        item.Center = result.Footprint.Center;
        _guideX = result.GuideX;
        _guideY = result.GuideY;
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);

        // A right-click that didn't drag the plan opens the item's menu.
        if (e.ChangedButton == MouseButton.Right && _drag == DragMode.Pan && !_rightMoved)
        {
            _drag = DragMode.None;
            ReleaseMouseCapture();
            var at = e.GetPosition(this);
            if (HitTest(at) is { } hit)
            {
                SelectedItem = hit.item;
                InvalidateVisual();
                ItemContextMenuRequested?.Invoke(this, hit.item);
            }
            else if (HitTestOpening(at) is { } opening)
            {
                OpeningContextMenuRequested?.Invoke(this, opening);
            }
            e.Handled = true;
            return;
        }

        if (_drag is DragMode.ViewAim or DragMode.ViewMove) IsPlacingView = false;
        if (_drag != DragMode.None)
        {
            _drag = DragMode.None;
            _guideX = _guideY = null;
            ReleaseMouseCapture();
            InvalidateVisual();
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _drag = DragMode.None;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var pos = e.GetPosition(this);
        var anchor = ToPlan(pos);
        _scale = Math.Clamp(_scale * (e.Delta > 0 ? 1.15 : 1 / 1.15), 0.05, 80);
        _origin = new Point(pos.X - anchor.X * _scale, pos.Y + anchor.Y * _scale);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;

        if (e.Key == Key.F) { ZoomToFit(); e.Handled = true; return; }
        if (e.Key == Key.Escape && IsPlacingView) { IsPlacingView = false; e.Handled = true; return; }

        if (SelectedItem is not { } item) return;
        double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 6 : 0.5;
        Vec2? move = e.Key switch
        {
            Key.Left => new Vec2(-step, 0),
            Key.Right => new Vec2(step, 0),
            Key.Up => new Vec2(0, step),
            Key.Down => new Vec2(0, -step),
            _ => null,
        };

        if (move is { } m)
        {
            item.Center += m;
            Edited();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _drag == DragMode.Item)
        {
            item.Center = _dragStartCenter;
            _drag = DragMode.None;
            ReleaseMouseCapture();
            Edited();
            e.Handled = true;
        }
    }

    private void Edited()
    {
        RecomputeConflicts();
        ItemsEdited?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }
}
