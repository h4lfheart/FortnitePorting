using CommunityToolkit.Mvvm.ComponentModel;

namespace FortnitePorting.Models.Locker;

public sealed partial class LockerCategoryOption : ObservableObject
{
    public EExportType Type { get; }
    public string Label { get; }

    [ObservableProperty]
    private bool _isSelected;

    public LockerCategoryOption(EExportType type, string label)
    {
        Type = type;
        Label = label;
    }
}

public sealed class LockerPreset
{
    public string Name { get; set; } = "My Locker";

    public string OutfitName { get; set; } = "None";
    public string OutfitPath { get; set; } = string.Empty;

    public string BackBlingName { get; set; } = "None";
    public string BackBlingPath { get; set; } = string.Empty;

    public string PickaxeName { get; set; } = "None";
    public string PickaxePath { get; set; } = string.Empty;

    public string GliderName { get; set; } = "None";
    public string GliderPath { get; set; } = string.Empty;

    public string EmoteName { get; set; } = "None";
    public string EmotePath { get; set; } = string.Empty;
}
