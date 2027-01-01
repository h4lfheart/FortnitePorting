using Avalonia;
using Avalonia.Controls;

namespace FortnitePorting.Controls.Navigation.Sidebar;

public partial class SidebarItemText : UserControl, ISidebarItem
{
    [GeneratedDirectProperty]
    public partial string Text { get; set; }

    public SidebarItemText()
    {
        InitializeComponent();
    }
    
    public SidebarItemText(string text = "") : this()
    {
        Text = text;
    }
}