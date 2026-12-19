using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Persistence;

namespace AnnexPlanning.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    public MainViewModel()
    {
        OpenFolderCommand = new RelayCommand(OpenFolder);
        ReloadCommand = new RelayCommand(Reload, () => Project is not null);
        SaveCommand = new RelayCommand(() => Save(), () => Project is not null);
        AddSelectedDefinitionCommand = new RelayCommand(() => AddItem(SelectedDefinition?.Definition, null), () => Project is not null && SelectedDefinition is not null);
        StageUnplacedCommand = new RelayCommand(StageUnplaced, () => Project is not null);
        RotateLeftCommand = new RelayCommand(() => Selected?.Rotate(-90), () => Selected is not null);
        RotateRightCommand = new RelayCommand(() => Selected?.Rotate(90), () => Selected is not null);
        DeleteCommand = new RelayCommand(DeleteSelected, () => Selected is not null);
        DuplicateCommand = new RelayCommand(DuplicateSelected, () => Selected is not null);
        PropertiesCommand = new RelayCommand(() => PropertiesRequested?.Invoke(this, EventArgs.Empty), () => Selected is not null);
        OnFloorCommand = new RelayCommand(() => Selected?.SetOnFloor(), () => Selected is not null);
        TopAtCeilingCommand = new RelayCommand(() => Selected?.SetTopAtCeiling(), () => Selected is not null);
    }

    // ------------------------------------------------------------------ state

    private Project? _project;
    public Project? Project
    {
        get => _project;
        private set { if (SetProperty(ref _project, value)) OnPropertyChanged(nameof(Title)); }
    }

    public ObservableCollection<DefinitionViewModel> Definitions { get; } = new();
    public ObservableCollection<Diagnostic> Diagnostics { get; } = new();

    private DefinitionViewModel? _selectedDefinition;
    public DefinitionViewModel? SelectedDefinition
    {
        get => _selectedDefinition;
        set => SetProperty(ref _selectedDefinition, value);
    }

    private PlacedItem? _selectedItem;
    /// <summary>The item selected on the plan; bound two-way to the canvas.</summary>
    public PlacedItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (!SetProperty(ref _selectedItem, value)) return;
            Selected = value is not null && Project is not null && Project.DefinitionsById.TryGetValue(value.DefinitionId, out var def)
                ? new ItemViewModel(value, def, Project, OnItemsEdited)
                : null;
        }
    }

    private ItemViewModel? _selected;
    public ItemViewModel? Selected
    {
        get => _selected;
        private set => SetProperty(ref _selected, value);
    }

    /// <summary>The eye-level view marker; bound two-way to the canvas, which creates it.</summary>
    public ViewMarker? View
    {
        get => Project?.View;
        set
        {
            if (Project is null || ReferenceEquals(Project.View, value)) return;
            Project.View = value;
            IsDirty = true;
            OnPropertyChanged();
        }
    }

    private bool _isPlacingView;
    /// <summary>True while the next click-and-drag on the plan places the view marker.</summary>
    public bool IsPlacingView { get => _isPlacingView; set => SetProperty(ref _isPlacingView, value); }

    private int _revision;
    /// <summary>Bumped on every edit; the canvas redraws when it changes.</summary>
    public int Revision
    {
        get => _revision;
        private set => SetProperty(ref _revision, value);
    }

    private bool _isDirty;
    public bool IsDirty
    {
        get => _isDirty;
        private set { if (SetProperty(ref _isDirty, value)) OnPropertyChanged(nameof(Title)); }
    }

    public string Title => "Annex Planner" + (Project is null ? "" : $" — {Project.Folder}") + (IsDirty ? " *" : "");

    private bool _showFloorItems = true;
    public bool ShowFloorItems { get => _showFloorItems; set => SetProperty(ref _showFloorItems, value); }

    private bool _showWallItems = true;
    public bool ShowWallItems { get => _showWallItems; set => SetProperty(ref _showWallItems, value); }

    private bool _snapEnabled = true;
    public bool SnapEnabled { get => _snapEnabled; set => SetProperty(ref _snapEnabled, value); }

    private bool _showWallNames = true;
    public bool ShowWallNames { get => _showWallNames; set => SetProperty(ref _showWallNames, value); }

    private string _statusText = "";
    public string StatusText { get => _statusText; set => SetProperty(ref _statusText, value); }

    private string _cursorText = "";
    public string CursorText { get => _cursorText; set => SetProperty(ref _cursorText, value); }

    /// <summary>Set by the window: where new items go (the middle of the visible plan).</summary>
    public Func<Vec2>? ViewCenterProvider { get; set; }

    // ------------------------------------------------------------------ commands

    public ICommand OpenFolderCommand { get; }
    public ICommand ReloadCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand AddSelectedDefinitionCommand { get; }
    public ICommand StageUnplacedCommand { get; }
    public ICommand RotateLeftCommand { get; }
    public ICommand RotateRightCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand DuplicateCommand { get; }
    public ICommand PropertiesCommand { get; }

    /// <summary>Raised by <see cref="PropertiesCommand"/>; the window opens the Properties dialog for <see cref="Selected"/>.</summary>
    public event EventHandler? PropertiesRequested;
    public ICommand OnFloorCommand { get; }
    public ICommand TopAtCeilingCommand { get; }

    // ------------------------------------------------------------------ operations

    public void Load(string folder)
    {
        try
        {
            var project = ProjectLoader.Load(folder);
            UserFolders.SaveLastFolder(project.Folder);
            SelectedItem = null;
            Project = project;

            Definitions.Clear();
            foreach (var d in project.Definitions) Definitions.Add(new DefinitionViewModel(d));

            Diagnostics.Clear();
            foreach (var d in project.Diagnostics.OrderByDescending(d => d.Severity)) Diagnostics.Add(d);

            IsDirty = project.ItemsAdjustedOnLoad;
            UpdatePlacedCounts();
            OnPropertyChanged(nameof(View));
            Revision++;

            int warnings = project.Diagnostics.Count(d => d.Severity >= Severity.Warning);
            StatusText = $"{project.Plan.Walls.Count} walls, {project.Plan.Openings.Count} openings, {project.Definitions.Count} cabinets, {project.Items.Count} placed"
                         + (warnings > 0 ? $" — {warnings} warning(s), see Messages" : "");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Couldn't load {folder}:\n\n{ex.Message}", "Annex Planner", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenFolder()
    {
        if (!ConfirmDiscard()) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Folder with Walls.txt and Cabinets.json",
            InitialDirectory = Project?.Folder,
        };
        if (dialog.ShowDialog() != true) return;
        if (!ProjectLoader.LooksLikeProjectFolder(dialog.FolderName))
        {
            MessageBox.Show($"There's no {ProjectLoader.WallsFileName} in {dialog.FolderName}.", "Annex Planner", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Load(dialog.FolderName);
    }

    private void Reload()
    {
        if (Project is null || !ConfirmDiscard()) return;
        Load(Project.Folder);
    }

    public bool Save()
    {
        if (Project is null) return true;
        try
        {
            LayoutStore.Save(Project.LayoutPath, Project.Items, Project.View);
            var saved = $"Saved {Project.Items.Count} items to {Path.GetFileName(Project.LayoutPath)}";
            if (Project.WallsDirty)
            {
                WallsEditor.Save(Project.WallsPath, Project.WallsText);
                Project.WallsDirty = false;
                saved += $", door/window changes to {Path.GetFileName(Project.WallsPath)}";
            }
            if (Project.DefinitionsDirty)
            {
                CabinetsWriter.Save(Project.CabinetsPath, Project.Definitions);
                Project.DefinitionsDirty = false;
                saved += $" and cabinet changes to {Path.GetFileName(Project.CabinetsPath)}";
            }
            IsDirty = false;
            StatusText = saved + ".";
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Couldn't save:\n\n{ex.Message}", "Annex Planner", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    /// <summary>Asks about unsaved changes. Returns false if the user cancels.</summary>
    public bool ConfirmDiscard()
    {
        if (!IsDirty) return true;
        var answer = MessageBox.Show("Save changes to the layout first?", "Annex Planner", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer switch
        {
            MessageBoxResult.Yes => Save(),
            MessageBoxResult.No => true,
            _ => false,
        };
    }

    public void AddItem(ItemDefinition? def, Vec2? at)
    {
        if (Project is null || def is null) return;
        var center = at ?? ViewCenterProvider?.Invoke() ?? Project.Plan.Bounds.Center;
        var item = Project.CreateItem(def, center);
        Project.Items.Add(item);
        SelectedItem = item;
        OnItemsEdited();
    }

    /// <summary>Puts every cabinet that isn't on the plan yet in rows below the plan, ready to drag into place.</summary>
    private void StageUnplaced()
    {
        if (Project is null) return;
        var placed = Project.Items.Select(i => i.DefinitionId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var todo = Project.Definitions.Where(d => !placed.Contains(d.Id)).ToList();
        if (todo.Count == 0) { StatusText = "Every cabinet is already on the plan."; return; }

        var bounds = Project.Plan.Bounds;
        double gap = 6, rowWidth = Math.Max(bounds.Width, 240);
        double x = bounds.MinX, y = bounds.MinY - 36, rowDepth = 0;
        foreach (var group in todo.GroupBy(d => d.Mount).OrderBy(g => g.Key))
        {
            foreach (var def in group)
            {
                if (x + def.Width > bounds.MinX + rowWidth)
                {
                    x = bounds.MinX;
                    y -= rowDepth + gap * 3;
                    rowDepth = 0;
                }
                Project.Items.Add(Project.CreateItem(def, new Vec2(x + def.Width / 2, y - def.Depth / 2)));
                x += def.Width + gap;
                rowDepth = Math.Max(rowDepth, def.Depth);
            }
            x = bounds.MinX;
            y -= rowDepth + gap * 6;
            rowDepth = 0;
        }
        StatusText = $"Staged {todo.Count} cabinets below the plan. Use Zoom to fit to see them.";
        OnItemsEdited();
    }

    private void DeleteSelected()
    {
        if (Project is null || SelectedItem is null) return;
        Project.Items.Remove(SelectedItem);
        SelectedItem = null;
        OnItemsEdited();
    }

    private void DuplicateSelected()
    {
        if (Project is null || Selected is null) return;
        var src = Selected.Item;
        var copy = new PlacedItem
        {
            DefinitionId = src.DefinitionId,
            X = src.X + 12,
            Y = src.Y - 12,
            Rotation = src.Rotation,
            Elevation = src.Elevation,
        };
        Project.Items.Add(copy);
        SelectedItem = copy;
        OnItemsEdited();
    }

    /// <summary>Called after any change to the items, from the canvas or the properties panel.</summary>
    public void OnItemsEdited()
    {
        IsDirty = true;
        Selected?.Refresh();
        UpdatePlacedCounts();
        Revision++;
    }

    /// <summary>
    /// Applies the Properties window: the cabinet's own values (shared by every copy, written to Cabinets.json on save)
    /// and this placement. A null elevation means the user left the height alone: it then follows the cabinet
    /// (see <see cref="Project.ReplaceDefinition"/>), and switching between base and upper moves it to the new default.
    /// </summary>
    public void ApplyCabinetEdit(PlacedItem item, ItemDefinition updated, double x, double y, int rotation, double? elevation)
    {
        if (Project is null) return;
        var before = Project.DefinitionsById.TryGetValue(updated.Id, out var b) ? b : updated;
        Project.ReplaceDefinition(updated);

        int i = Definitions.ToList().FindIndex(d => d.Id.Equals(updated.Id, StringComparison.OrdinalIgnoreCase));
        if (i >= 0)
        {
            bool wasSelected = ReferenceEquals(SelectedDefinition, Definitions[i]);
            Definitions[i] = new DefinitionViewModel(updated);
            if (wasSelected) SelectedDefinition = Definitions[i];
        }

        item.X = x;
        item.Y = y;
        item.Rotation = PlacedItem.NormalizeRotation(rotation);
        if (elevation is { } e) item.Elevation = e;
        else if (before.Mount != updated.Mount) item.Elevation = Project.DefaultElevation(updated);

        // Re-create the panel's view of the item so it picks up the new size and mount.
        SelectedItem = null;
        SelectedItem = item;
        OnItemsEdited();
    }

    /// <summary>Applies the door/window Properties window: rewrites its Walls.txt line and lays the plan out again.</summary>
    public void ApplyOpeningEdit(Opening opening, OpeningEdit edit)
    {
        if (Project is null) return;
        try
        {
            Project.EditOpening(opening, edit);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Couldn't apply that change:\n\n{ex.Message}", "Annex Planner", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Diagnostics.Clear();
        foreach (var d in Project.Diagnostics.OrderByDescending(d => d.Severity)) Diagnostics.Add(d);
        IsDirty = true;
        Revision++;
    }

    /// <summary>How many placed items use the given cabinet.</summary>
    public int CopiesOf(string definitionId) =>
        Project?.Items.Count(i => i.DefinitionId.Equals(definitionId, StringComparison.OrdinalIgnoreCase)) ?? 0;

    public void RotateSelected(int degrees) => Selected?.Rotate(degrees);

    /// <summary>Called after the view marker was moved or turned (on the plan or in the eye view).</summary>
    public void OnViewEdited()
    {
        IsDirty = true;
        OnPropertyChanged(nameof(View));
        Revision++;
    }

    private void UpdatePlacedCounts()
    {
        if (Project is null) return;
        var counts = Project.Items.GroupBy(i => i.DefinitionId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        foreach (var d in Definitions) d.PlacedCount = counts.GetValueOrDefault(d.Id);
    }
}
