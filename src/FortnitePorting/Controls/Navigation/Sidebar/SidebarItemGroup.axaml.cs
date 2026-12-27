using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;

namespace FortnitePorting.Controls.Navigation.Sidebar;

public partial class SidebarItemGroup : UserControl, ISidebarItem
{
    [GeneratedDirectProperty]
    public partial string Title { get; set; }

    [GeneratedDirectProperty]
    public partial bool IsExpanded { get; set; }

    [GeneratedDirectProperty]
    public partial bool IsCollapsible { get; set; }

    [GeneratedDirectProperty]
    public partial Control? HeaderContent { get; set; }

    [GeneratedDirectProperty]
    public partial MaterialIconKind ChevronIcon { get; set; }

    public ObservableCollection<ISidebarItem> Items { get; } = [];

    public SidebarItemGroup()
    {
        Title = string.Empty;
        IsExpanded = true;
        IsCollapsible = true;
        ChevronIcon = MaterialIconKind.ChevronDown;
        InitializeComponent();
        this.GetObservable(IsExpandedProperty).Subscribe(expanded =>
            ChevronIcon = expanded ? MaterialIconKind.ChevronDown : MaterialIconKind.ChevronRight);
    }

    public SidebarItemGroup(string title, bool isExpanded = true, bool isCollapsible = true) : this()
    {
        Title = title;
        IsExpanded = isExpanded;
        IsCollapsible = isCollapsible;
    }

    [RelayCommand]
    private void Toggle()
    {
        if (!IsCollapsible) return;
        IsExpanded = !IsExpanded;
    }
}