using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace FortnitePorting.Controls.ScrollingCards;

public partial class ScrollingBackground : UserControl
{
    public static readonly StyledProperty<IEnumerable<ScrollingCardItem>> ItemsProperty =
        AvaloniaProperty.Register<ScrollingBackground, IEnumerable<ScrollingCardItem>>(nameof(Items), []);

    public IEnumerable<ScrollingCardItem> Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    [GeneratedStyledProperty]
    public partial ICommand? CardCommand { get; set; }

    [GeneratedStyledProperty(DefaultValue = true)]
    public partial bool IsInteractive { get; set; }

    [GeneratedStyledProperty(DefaultValue = 10d)]
    public partial double CardGap { get; set; }

    [GeneratedStyledProperty(DefaultValue = 0.14d)]
    public partial double ImageOpacity { get; set; }

    public ScrollingBackground()
    {
        InitializeComponent();
    }
}
