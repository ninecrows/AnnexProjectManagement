using AnnexPlanning.Core.Model;

namespace AnnexPlanning.App.ViewModels;

/// <summary>A row in the cabinet list.</summary>
public sealed class DefinitionViewModel : ObservableObject
{
    public DefinitionViewModel(ItemDefinition definition) => Definition = definition;

    public ItemDefinition Definition { get; }
    public string Id => Definition.Id;
    public string SizeText => $"{Definition.Width:0.##} × {Definition.Depth:0.##} × {Definition.Height:0.##}";
    /// <summary>The type text from Cabinets.json, e.g. "2 Doors 1 Drawer".</summary>
    public string Description => Definition.Type;
    public string Kind => (Definition.Mount == MountType.Wall ? "upper" : "base") + (Definition.IsCorner ? ", corner" : "");

    private int _placedCount;
    public int PlacedCount
    {
        get => _placedCount;
        set { if (SetProperty(ref _placedCount, value)) OnPropertyChanged(nameof(IsPlaced)); }
    }

    public bool IsPlaced => PlacedCount > 0;
}
