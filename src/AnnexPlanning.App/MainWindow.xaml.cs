using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using AnnexPlanning.App.Controls;
using AnnexPlanning.App.ViewModels;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Units;

namespace AnnexPlanning.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;

        vm.ViewCenterProvider = () => Plan.ViewCenter;
        Plan.ItemsEdited += (_, _) => vm.OnItemsEdited();
        Plan.ViewEdited += (_, _) => { vm.OnViewEdited(); ShowEyeView(activate: false); };
        Plan.ItemPropertiesRequested += (_, item) => EditCabinet(item);
        Plan.ItemContextMenuRequested += (_, item) => ShowItemMenu(item);
        Plan.OpeningPropertiesRequested += (_, opening) => EditOpening(opening);
        Plan.OpeningContextMenuRequested += (_, opening) => ShowOpeningMenu(opening);
        vm.PropertiesRequested += (_, _) => { if (vm.Selected is { } sel) EditCabinet(sel.Item); };
        Plan.CursorMoved += (_, p) => vm.CursorText = $"x {LengthFormatter.FeetInches(p.X)}   y {LengthFormatter.FeetInches(p.Y)}";
    }

    private void ShowItemMenu(PlacedItem item)
    {
        MenuItem Item(string header, Action action, string? gesture = null)
        {
            var mi = new MenuItem { Header = header, InputGestureText = gesture ?? "" };
            mi.Click += (_, _) => action();
            return mi;
        }

        var menu = new ContextMenu
        {
            PlacementTarget = Plan,
            Placement = PlacementMode.MousePoint,
            Items =
            {
                Item("Properties…", () => EditCabinet(item), "Double-click"),
                new Separator(),
                Item("Rotate right 90°", () => _vm.RotateSelected(90), "R"),
                Item("Rotate left 90°", () => _vm.RotateSelected(-90), "Shift+R"),
                Item("Duplicate", () => _vm.DuplicateCommand.Execute(null), "Ctrl+D"),
                new Separator(),
                Item("Delete", () => _vm.DeleteCommand.Execute(null), "Del"),
            },
        };
        menu.IsOpen = true;
    }

    private void ShowOpeningMenu(Opening opening)
    {
        var mi = new MenuItem
        {
            Header = (opening.Kind == OpeningKind.Door ? "Door" : "Window") + " properties…",
            InputGestureText = "Double-click",
        };
        mi.Click += (_, _) => EditOpening(opening);
        var menu = new ContextMenu { PlacementTarget = Plan, Placement = PlacementMode.MousePoint, Items = { mi } };
        menu.IsOpen = true;
    }

    private void EditOpening(Opening opening)
    {
        if (opening.Line <= 0) return;
        var dialog = new OpeningPropertiesWindow(opening) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Edit is { } edit)
            _vm.ApplyOpeningEdit(opening, edit);
        Plan.Focus();
    }

    private void EditCabinet(PlacedItem item)
    {
        if (_vm.Project is not { } project || !project.DefinitionsById.TryGetValue(item.DefinitionId, out var def)) return;
        var dialog = new CabinetPropertiesWindow(item, def, _vm.CopiesOf(def.Id)) { Owner = this };
        if (dialog.ShowDialog() == true)
            _vm.ApplyCabinetEdit(item, dialog.Definition, dialog.X, dialog.Y, dialog.Rotation, dialog.Elevation);
        Plan.Focus();
    }

    private EyeViewWindow? _eyeView;

    private void EyeView_Click(object sender, RoutedEventArgs e) => ShowEyeView(activate: true);

    private void ShowEyeView(bool activate)
    {
        if (_eyeView is null)
        {
            _eyeView = new EyeViewWindow(_vm) { Owner = this, ShowActivated = activate, Icon = Icon };
            _eyeView.Closed += (_, _) => _eyeView = null;
            _eyeView.Show();
        }
        else if (activate)
        {
            _eyeView.Activate();
        }
    }

    private void ZoomToFit_Click(object sender, RoutedEventArgs e)
    {
        Plan.ZoomToFit();
        Plan.Focus();
    }

    private void Definitions_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm.SelectedDefinition is { } d)
        {
            _vm.AddItem(d.Definition, null);
            Plan.Focus();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!_vm.ConfirmDiscard()) e.Cancel = true;
    }
}
