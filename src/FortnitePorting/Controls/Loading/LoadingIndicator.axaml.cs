using Avalonia;
using Avalonia.Controls;

namespace FortnitePorting.Controls.Loading;

public partial class LoadingIndicator : UserControl
{
    [GeneratedDirectProperty]
    public partial string Status { get; set; }

    [GeneratedDirectProperty]
    public partial string Subtitle { get; set; }

    [GeneratedDirectProperty]
    public partial double Value { get; set; }

    [GeneratedDirectProperty]
    public partial double Maximum { get; set; }

    [GeneratedDirectProperty]
    public partial bool IsIndeterminate { get; set; }

    public LoadingIndicator()
    {
        Status = string.Empty;
        Subtitle = string.Empty;
        InitializeComponent();
    }
}
