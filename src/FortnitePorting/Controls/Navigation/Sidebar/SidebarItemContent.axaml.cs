using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace FortnitePorting.Controls.Navigation.Sidebar;

public partial class SidebarItemContent : UserControl, ISidebarItem
{
    [GeneratedDirectProperty]
    public partial Control? Content { get; set; }
    
    public SidebarItemContent()
    {
        InitializeComponent();
    }
}