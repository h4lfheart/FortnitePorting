using Avalonia.Controls;
using Lucdem.Avalonia.SourceGenerators.Attributes;

namespace FortnitePorting.Controls.ScrollingCards;

public partial class ScrollingCardOverlay : UserControl
{
    [AvaStyledProperty] private string? _title;
    [AvaStyledProperty] private string? _artist;

    public ScrollingCardOverlay()
    {
        InitializeComponent();
    }
}
