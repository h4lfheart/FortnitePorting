using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Material.Icons;

namespace FortnitePorting.Controls.Settings;

public partial class SettingsItem : UserControl
{
    [GeneratedDirectProperty]
    public partial string Title { get; set; }

    [GeneratedDirectProperty]
    public partial string Description { get; set; }

    [GeneratedDirectProperty]
    public partial Control? Header { get; set; }

    [GeneratedDirectProperty]
    public partial Control? TitleContent { get; set; }

    [GeneratedDirectProperty]
    public partial Control? Content { get; set; }

    [GeneratedDirectProperty]
    public partial Control? Footer { get; set; }

    public SettingsItemModel Model { get; } = new();

    public SettingsItem()
    {
        InitializeComponent();
    }
}

public partial class SettingsItemModel : ObservableObject
{
    
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ExpandButtonIcon))] private bool _isExpanded;
    
    public MaterialIconKind ExpandButtonIcon => IsExpanded ? MaterialIconKind.ChevronUp : MaterialIconKind.ChevronDown;
}