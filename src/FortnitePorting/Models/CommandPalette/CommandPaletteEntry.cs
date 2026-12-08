using System;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Material.Icons;

namespace FortnitePorting.Models.CommandPalette;

public sealed partial class CommandPaletteEntry : ObservableObject
{
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public required ECommandGroup Group { get; init; }
    public MaterialIconKind Icon { get; init; } = MaterialIconKind.ChevronRight;
    public Bitmap? IconBitmap { get; init; }
    public bool IsEnabled { get; init; } = true;
    public required Action Execute { get; init; }

    [ObservableProperty] private bool _showGroupHeader;
}
