using Avalonia;
using Avalonia.Controls;

namespace FortnitePorting.Controls.ScrollingCards;

public partial class ScrollingCardOverlay : UserControl
{
    [GeneratedStyledProperty]
    public partial string? Title { get; set; }

    [GeneratedStyledProperty]
    public partial string? Artist { get; set; }

    public ScrollingCardOverlay()
    {
        InitializeComponent();
    }
}
