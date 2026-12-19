using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using AnnexPlanning.App.ViewModels;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Scene;
using AnnexPlanning.Core.Units;

namespace AnnexPlanning.App.Controls;

/// <summary>
/// First-person view from the view marker, at eye height, in the marker's direction. Rebuilt whenever the plan or
/// marker changes. Keys: ←/→ turn (Shift: finer), ↑/↓ walk (Shift: finer), Page Up/Down raise or lower the eye.
///
/// Plan coordinates map to WPF 3D as (x, y, height) → (X = x, Y = height, Z = -y), so plan north is -Z.
/// </summary>
public sealed class EyeViewWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly Viewport3D _viewport = new() { ClipToBounds = true };
    private readonly PerspectiveCamera _camera = new() { NearPlaneDistance = 1, FarPlaneDistance = 20000, UpDirection = new Vector3D(0, 1, 0) };
    private readonly ModelVisual3D _sceneVisual = new();
    private readonly TextBlock _info = new() { Margin = new Thickness(8, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _empty = new()
    {
        Text = "Click 'Place view' on the plan, then click where you're standing and drag toward where you're looking.",
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24), Foreground = Brushes.Gray, FontSize = 14,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Slider _fov = new() { Minimum = 40, Maximum = 110, Width = 160, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Field of view" };
    private bool _updatingSlider;

    public EyeViewWindow(MainViewModel vm)
    {
        _vm = vm;
        Title = "Eye-level view";
        Width = 900;
        Height = 600;
        Background = Brushes.White;

        _viewport.Camera = _camera;
        _viewport.Children.Add(_sceneVisual);
        _viewport.Children.Add(new ModelVisual3D
        {
            Content = new Model3DGroup
            {
                Children =
                {
                    new AmbientLight(Color.FromRgb(0x70, 0x70, 0x70)),
                    new DirectionalLight(Color.FromRgb(0xB0, 0xB0, 0xB0), new Vector3D(-0.4, -1, -0.6)),
                    new DirectionalLight(Color.FromRgb(0x50, 0x50, 0x50), new Vector3D(0.6, -0.4, 0.8)),
                },
            },
        });

        var bar = new DockPanel { Background = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)) };
        var fovPanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(8, 4, 8, 4) };
        fovPanel.Children.Add(new TextBlock { Text = "Field of view", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        fovPanel.Children.Add(_fov);
        DockPanel.SetDock(fovPanel, Dock.Right);
        bar.Children.Add(fovPanel);
        bar.Children.Add(_info);
        _fov.ValueChanged += (_, e) =>
        {
            if (_updatingSlider || _vm.View is not { } m) return;
            m.FieldOfView = e.NewValue;
            _vm.OnViewEdited();
        };

        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        var stage = new Grid { Background = new SolidColorBrush(Color.FromRgb(0xDD, 0xE6, 0xEE)) };
        stage.Children.Add(_viewport);
        stage.Children.Add(_empty);
        root.Children.Add(stage);
        Content = root;

        _vm.PropertyChanged += OnVmChanged;
        Closed += (_, _) => _vm.PropertyChanged -= OnVmChanged;
        RebuildScene();
        UpdateCamera();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.Project):
            case nameof(MainViewModel.Revision):
                RebuildScene();
                UpdateCamera();
                break;
            case nameof(MainViewModel.View):
                UpdateCamera();
                break;
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_vm.View is not { } m) return;
        bool fine = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        switch (e.Key)
        {
            case Key.Left: m.Heading = ViewMarker.NormalizeHeading(m.Heading - (fine ? 2 : 10)); break;
            case Key.Right: m.Heading = ViewMarker.NormalizeHeading(m.Heading + (fine ? 2 : 10)); break;
            case Key.Up: m.Position += m.Direction * (fine ? 1 : 6); break;
            case Key.Down: m.Position -= m.Direction * (fine ? 1 : 6); break;
            case Key.PageUp: m.EyeHeight = Math.Min(m.EyeHeight + 2, (_vm.Project?.Plan.CeilingHeight ?? 96) - 2); break;
            case Key.PageDown: m.EyeHeight = Math.Max(m.EyeHeight - 2, 12); break;
            default: return;
        }
        e.Handled = true;
        _vm.OnViewEdited();
    }

    private void UpdateCamera()
    {
        var m = _vm.View;
        _empty.Visibility = m is null ? Visibility.Visible : Visibility.Collapsed;
        _viewport.Visibility = m is null ? Visibility.Hidden : Visibility.Visible;
        if (m is null)
        {
            _info.Text = "";
            return;
        }

        var d = m.Direction;
        _camera.Position = new Point3D(m.X, m.EyeHeight, -m.Y);
        _camera.LookDirection = new Vector3D(d.X, 0, -d.Y);
        _camera.FieldOfView = m.FieldOfView;

        _updatingSlider = true;
        _fov.Value = m.FieldOfView;
        _updatingSlider = false;

        _info.Text = $"At x {LengthFormatter.FeetInches(m.X)}, y {LengthFormatter.FeetInches(m.Y)} · eye {LengthFormatter.FeetInches(m.EyeHeight)} · facing {m.Heading:0}° "
                     + "   (←/→ turn, ↑/↓ walk, PgUp/PgDn eye height, Shift = finer)";
    }

    // ------------------------------------------------------------------ scene

    private static readonly Dictionary<SceneKind, Material> Materials = new()
    {
        [SceneKind.Floor] = Solid(0xC9, 0xB2, 0x8E),
        [SceneKind.Ceiling] = Solid(0xF7, 0xF7, 0xF4),
        [SceneKind.Wall] = Solid(0xEE, 0xEA, 0xE2),
        [SceneKind.WindowGlass] = Solid(0x9C, 0xC8, 0xEA, 0x70),
        [SceneKind.BaseCabinet] = Solid(0xD8, 0xC0, 0x98),
        [SceneKind.UpperCabinet] = Solid(0xC8, 0xD8, 0xE8),
        [SceneKind.CabinetFront] = Solid(0xB8, 0x98, 0x6C),
    };

    private static Material Solid(byte r, byte g, byte b, byte a = 0xFF)
    {
        var m = new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(a, r, g, b)));
        m.Freeze();
        return m;
    }

    private void RebuildScene()
    {
        var group = new Model3DGroup();
        if (_vm.Project is { } project)
        {
            var meshes = new Dictionary<SceneKind, MeshGeometry3D>();
            foreach (var box in SceneBuilder.Build(project))
            {
                if (!meshes.TryGetValue(box.Kind, out var mesh)) meshes[box.Kind] = mesh = new MeshGeometry3D();
                AddBox(mesh, box);
            }
            // Opaque first, glass last, so the glass blends over what's behind it.
            foreach (var (kind, mesh) in meshes.OrderBy(kv => kv.Key == SceneKind.WindowGlass ? 1 : 0))
            {
                mesh.Freeze();
                group.Children.Add(new GeometryModel3D(mesh, Materials[kind]) { BackMaterial = Materials[kind] });
            }
        }
        group.Freeze();
        _sceneVisual.Content = group;
    }

    /// <summary>Adds a box as six flat-shaded faces (separate vertices per face so edges stay crisp).</summary>
    private static void AddBox(MeshGeometry3D mesh, Box3 b)
    {
        // Plan (x, y, height) → WPF (X, Y-up, Z = -y).
        double x0 = b.MinX, x1 = b.MaxX, y0 = b.MinZ, y1 = b.MaxZ, z0 = -b.MaxY, z1 = -b.MinY;
        Point3D P(double x, double y, double z) => new(x, y, z);

        AddQuad(mesh, P(x1, y0, z0), P(x1, y1, z0), P(x1, y1, z1), P(x1, y0, z1), new Vector3D(1, 0, 0));
        AddQuad(mesh, P(x0, y0, z1), P(x0, y1, z1), P(x0, y1, z0), P(x0, y0, z0), new Vector3D(-1, 0, 0));
        AddQuad(mesh, P(x0, y1, z0), P(x0, y1, z1), P(x1, y1, z1), P(x1, y1, z0), new Vector3D(0, 1, 0));
        AddQuad(mesh, P(x0, y0, z1), P(x0, y0, z0), P(x1, y0, z0), P(x1, y0, z1), new Vector3D(0, -1, 0));
        AddQuad(mesh, P(x0, y0, z1), P(x1, y0, z1), P(x1, y1, z1), P(x0, y1, z1), new Vector3D(0, 0, 1));
        AddQuad(mesh, P(x1, y0, z0), P(x0, y0, z0), P(x0, y1, z0), P(x1, y1, z0), new Vector3D(0, 0, -1));
    }

    private static void AddQuad(MeshGeometry3D mesh, Point3D a, Point3D b, Point3D c, Point3D d, Vector3D normal)
    {
        int i = mesh.Positions.Count;
        mesh.Positions.Add(a); mesh.Positions.Add(b); mesh.Positions.Add(c); mesh.Positions.Add(d);
        for (int k = 0; k < 4; k++) mesh.Normals.Add(normal);

        // Wind the triangles counter-clockwise as seen from the side the normal points to.
        bool ccw = Vector3D.DotProduct(Vector3D.CrossProduct(b - a, c - a), normal) > 0;
        if (ccw)
        {
            mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i + 1); mesh.TriangleIndices.Add(i + 2);
            mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i + 2); mesh.TriangleIndices.Add(i + 3);
        }
        else
        {
            mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i + 2); mesh.TriangleIndices.Add(i + 1);
            mesh.TriangleIndices.Add(i); mesh.TriangleIndices.Add(i + 3); mesh.TriangleIndices.Add(i + 2);
        }
    }
}
