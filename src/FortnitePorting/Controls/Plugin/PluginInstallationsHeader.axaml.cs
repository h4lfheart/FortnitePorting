using Avalonia;
using Avalonia.Controls;

namespace FortnitePorting.Controls.Plugin;

public partial class PluginInstallationsHeader : UserControl
{
    [GeneratedStyledProperty(DefaultValue = "")]
    public partial string Title { get; set; }

    [GeneratedStyledProperty(DefaultValue = "")]
    public partial string Subtitle { get; set; }

    [GeneratedStyledProperty]
    public partial object? AddButtonContent { get; set; }

    public PluginInstallationsHeader()
    {
        InitializeComponent();
    }
}
