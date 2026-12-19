using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Persistence;
using AnnexPlanning.Core.Units;

namespace AnnexPlanning.App.Controls;

/// <summary>
/// Edits a door or window: size, position along its wall, and (doors) swing and hinge or (windows) sill height.
/// On OK, read <see cref="Edit"/>; the app rewrites that one line of Walls.txt and lays the plan out again.
/// </summary>
public sealed class OpeningPropertiesWindow : Window
{
    private readonly Opening _opening;
    private readonly TextBox _offset = new();
    private readonly TextBlock _fromEnd = new() { Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBox _width = new();
    private readonly TextBox _height = new();
    private readonly TextBox _sill = new();
    private readonly ComboBox _opens = new();
    private readonly ComboBox _hinge = new();
    private readonly TextBlock _error = new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), MaxWidth = 360 };

    private readonly WallDirection?[] _opensValues;
    private readonly WallEnd?[] _hingeValues;

    public OpeningEdit? Edit { get; private set; }

    public OpeningPropertiesWindow(Opening opening)
    {
        _opening = opening;
        var wall = opening.Wall;
        bool horizontal = wall.Orientation == AnnexPlanning.Core.Model.Orientation.Horizontal;
        bool door = opening.Kind == OpeningKind.Door;
        string startName = horizontal ? "left (L)" : "bottom (B)";
        string endName = horizontal ? "right (R)" : "top (T)";

        Title = $"{(door ? "Door" : "Window")} in wall {wall.Name}";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _offset.Text = Fmt(opening.Offset);
        _width.Text = Fmt(opening.Width);
        _height.Text = Fmt(opening.Height);
        _sill.Text = opening.SillHeight is { } s ? Fmt(s) : "";
        _offset.TextChanged += (_, _) => UpdateFromEnd();
        _width.TextChanged += (_, _) => UpdateFromEnd();

        _opensValues = horizontal
            ? new WallDirection?[] { null, WallDirection.Up, WallDirection.Down }
            : new WallDirection?[] { null, WallDirection.Left, WallDirection.Right };
        _opens.ItemsSource = _opensValues.Select(v => v is null ? "Into the room it was measured from" : $"Opens {v.ToString()!.ToLowerInvariant()}").ToList();
        _opens.SelectedIndex = Math.Max(0, Array.IndexOf(_opensValues, opening.Opens));

        _hingeValues = horizontal
            ? new WallEnd?[] { null, WallEnd.L, WallEnd.R }
            : new WallEnd?[] { null, WallEnd.B, WallEnd.T };
        _hinge.ItemsSource = _hingeValues.Select(v => v switch
        {
            null => $"Not given (hinged at the {startName} side)",
            WallEnd.L => "Left side",
            WallEnd.R => "Right side",
            WallEnd.T => "Top side",
            _ => "Bottom side",
        }).ToList();
        _hinge.SelectedIndex = Math.Max(0, Array.IndexOf(_hingeValues, opening.Hinge));

        var panel = new StackPanel { Margin = new Thickness(12), MinWidth = 360 };
        panel.Children.Add(new TextBlock
        {
            Text = $"{(door ? "Door" : "Window")} in wall {wall.Name} ({LengthFormatter.FeetInches(wall.Length)} long)",
            FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 6),
        });

        var rows = new List<(string, FrameworkElement)>
        {
            ($"From the {startName} end", _offset),
            ("", _fromEnd),
            ("Width", _width),
            ("Height", _height),
        };
        if (door)
        {
            rows.Add(("Swing", _opens));
            rows.Add(("Hinge", _hinge));
        }
        else
        {
            rows.Add(("Sill height (floor to bottom)", _sill));
        }
        panel.Children.Add(Form(rows));

        panel.Children.Add(new TextBlock
        {
            Text = $"Saved by rewriting line {opening.Line} of Walls.txt when you save the layout (the original is kept as Walls.txt.bak). Lengths: 36, 36\", 3', 3' 1.5\".",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, MaxWidth = 360, Margin = new Thickness(0, 8, 0, 0),
        });
        panel.Children.Add(_error);

        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        ok.Click += (_, _) => Accept();
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);

        Content = panel;
        UpdateFromEnd();
        Loaded += (_, _) => { _offset.Focus(); _offset.SelectAll(); };

        void UpdateFromEnd()
        {
            if (LengthParser.TryParse(_offset.Text, out var off) && LengthParser.TryParse(_width.Text, out var w))
                _fromEnd.Text = $"which is {LengthFormatter.FeetInches(wall.Length - off - w)} from the {endName} end";
            else
                _fromEnd.Text = "";
        }
    }

    private static string Fmt(double v) => LengthFormatter.Inches(Math.Round(v, 2));

    private static Grid Form(IReadOnlyList<(string label, FrameworkElement field)> rows)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 200 });
        for (int i = 0; i < rows.Count; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = rows[i].label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 10, 3), Foreground = Brushes.DimGray };
            Grid.SetRow(label, i);
            grid.Children.Add(label);
            var field = rows[i].field;
            if (field is not TextBlock) field.Margin = new Thickness(0, 3, 0, 3);
            Grid.SetRow(field, i);
            Grid.SetColumn(field, 1);
            grid.Children.Add(field);
        }
        return grid;
    }

    private void Accept()
    {
        try
        {
            var wall = _opening.Wall;
            double offset = Length(_offset.Text, "Position");
            double width = Positive(_width.Text, "Width");
            double height = Positive(_height.Text, "Height");
            if (offset < 0) throw new FormatException("Position can't be negative.");
            if (offset + width > wall.Length + 0.5)
                throw new FormatException($"That runs {LengthFormatter.FeetInches(offset + width - wall.Length)} past the end of the wall.");

            double? sill = null;
            if (_opening.Kind == OpeningKind.Window && !string.IsNullOrWhiteSpace(_sill.Text))
                sill = Length(_sill.Text, "Sill height");

            Edit = new OpeningEdit(
                offset, width, height,
                Opens: _opening.Kind == OpeningKind.Door ? _opensValues[Math.Max(0, _opens.SelectedIndex)] : null,
                Hinge: _opening.Kind == OpeningKind.Door ? _hingeValues[Math.Max(0, _hinge.SelectedIndex)] : null,
                SillHeight: sill);
            DialogResult = true;
        }
        catch (FormatException ex)
        {
            _error.Text = ex.Message;
        }
    }

    private static double Length(string text, string name) =>
        LengthParser.TryParse(text, out var v) ? v : throw new FormatException($"{name}: \"{text}\" isn't a length. Try 36, 36\", 3' or 3' 1.5\".");

    private static double Positive(string text, string name)
    {
        var v = Length(text, name);
        return v > 0 ? v : throw new FormatException($"{name} must be more than zero.");
    }
}
