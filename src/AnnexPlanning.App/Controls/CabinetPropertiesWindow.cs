using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Units;

namespace AnnexPlanning.App.Controls;

/// <summary>
/// Edits one placed cabinet: the cabinet itself (description, size, base or upper; shared by every copy and saved to
/// Cabinets.json) and this placement (position, rotation, height off the floor). Lengths accept 36, 36", 3', 3' 1.5".
/// After OK, read <see cref="Definition"/> and the placement properties.
/// </summary>
public sealed class CabinetPropertiesWindow : Window
{
    private readonly TextBox _type = new();
    private readonly TextBox _width = new();
    private readonly TextBox _depth = new();
    private readonly TextBox _height = new();
    private readonly ComboBox _mount = new() { ItemsSource = new[] { "Base (on floor)", "Upper (wall mounted)" } };
    private readonly TextBox _x = new();
    private readonly TextBox _y = new();
    private readonly ComboBox _rotation = new() { ItemsSource = new[] { "0° (front faces down)", "90° (front faces left)", "180° (front faces up)", "270° (front faces right)" } };
    private readonly TextBox _bottom = new();
    private readonly TextBlock _error = new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly ItemDefinition _original;
    private readonly string _bottomInitial;

    public ItemDefinition Definition { get; private set; }
    public double X { get; private set; }
    public double Y { get; private set; }
    public int Rotation { get; private set; }
    /// <summary>Height of the bottom above the floor if the user changed it; null if left as it was.</summary>
    public double? Elevation { get; private set; }

    public CabinetPropertiesWindow(PlacedItem item, ItemDefinition def, int copies)
    {
        _original = def;
        Definition = def;
        Title = $"Cabinet {def.Id}";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _type.Text = def.Type;
        _width.Text = Fmt(def.Width);
        _depth.Text = Fmt(def.Depth);
        _height.Text = Fmt(def.Height);
        _mount.SelectedIndex = def.Mount == MountType.Wall ? 1 : 0;
        _x.Text = Fmt(item.X);
        _y.Text = Fmt(item.Y);
        _rotation.SelectedIndex = PlacedItem.NormalizeRotation(item.Rotation) / 90;
        _bottom.Text = Fmt(item.Elevation);
        _bottomInitial = _bottom.Text;

        var panel = new StackPanel { Margin = new Thickness(12), MinWidth = 340 };

        panel.Children.Add(Heading($"Cabinet {def.Id}" + (copies > 1 ? $" — changes apply to all {copies} copies" : "")));
        panel.Children.Add(Form(
            ("Description", _type),
            ("Width (across the front)", _width),
            ("Depth (front to back)", _depth),
            ("Height", _height),
            ("Mount", _mount)));
        panel.Children.Add(new TextBlock { Text = "Saved to Cabinets.json when you save the layout. Type containing \"corner\" marks a corner cabinet.", Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 10), MaxWidth = 340 });

        panel.Children.Add(Heading("This placement"));
        panel.Children.Add(Form(
            ("Center X", _x),
            ("Center Y", _y),
            ("Rotation", _rotation),
            ("Bottom above floor", _bottom)));
        panel.Children.Add(_error);

        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        ok.Click += (_, _) => Accept();
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);

        Content = panel;
        Loaded += (_, _) => { _type.Focus(); _type.SelectAll(); };
    }

    private static string Fmt(double v) => LengthFormatter.Inches(Math.Round(v, 3));

    private static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 6) };

    private static Grid Form(params (string label, FrameworkElement field)[] rows)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 160 });
        for (int i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = rows[i].label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 10, 3), Foreground = Brushes.DimGray };
            Grid.SetRow(label, i);
            grid.Children.Add(label);
            var field = rows[i].field;
            field.Margin = new Thickness(0, 3, 0, 3);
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
            double w = Positive(_width.Text, "Width");
            double d = Positive(_depth.Text, "Depth");
            double h = Positive(_height.Text, "Height");
            var mount = _mount.SelectedIndex == 1 ? MountType.Wall : MountType.Floor;
            var x = Length(_x.Text, "Center X");
            var y = Length(_y.Text, "Center Y");
            var bottom = Length(_bottom.Text, "Bottom above floor");

            Definition = _original with { Type = _type.Text.Trim(), Width = w, Depth = d, Height = h, Mount = mount };
            X = x;
            Y = y;
            Rotation = Math.Max(0, _rotation.SelectedIndex) * 90;

            // Untouched height: leave it to the app (it follows the cabinet if it was at the default height).
            Elevation = _bottom.Text.Trim() == _bottomInitial.Trim() ? null : bottom;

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
