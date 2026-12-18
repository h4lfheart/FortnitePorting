using System.Collections.Generic;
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

public sealed class LockerEquippedSlot(EExportType type, string label, string name, string path)
{
    public EExportType Type { get; } = type;
    public string Label { get; } = label;
    public string Name { get; } = name;
    public string Path { get; } = path;
}

public sealed class LockerPresetItem
{
    public string Name { get; set; } = "None";
    public string Path { get; set; } = string.Empty;
}

public sealed class LockerEmoteWheelEntry
{
    public int SlotNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
}

public sealed class LockerPreset
{
    public int SchemaVersion { get; set; } = 1;
    public string Name { get; set; } = "My Locker";
    public string Group { get; set; } = "Full";

    // New format: only slots belonging to Group are stored in Items.
    public Dictionary<string, LockerPresetItem> Items { get; set; } = [];
    public List<LockerPresetItem> EmoteWheel { get; set; } = [];

    // Legacy properties remain so presets created by older simulator builds still load.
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
