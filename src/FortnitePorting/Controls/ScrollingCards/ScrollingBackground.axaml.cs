using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace FortnitePorting.Controls.ScrollingCards;

public partial class ScrollingBackground : UserControl
{
    public static readonly StyledProperty<IEnumerable<ScrollingCardItem>> ItemsProperty =
        AvaloniaProperty.Register<ScrollingBackground, IEnumerable<ScrollingCardItem>>(nameof(Items), []);

    public static readonly StyledProperty<ICommand?> CardCommandProperty =
        AvaloniaProperty.Register<ScrollingBackground, ICommand?>(nameof(CardCommand));

    public static readonly StyledProperty<bool> IsInteractiveProperty =
        AvaloniaProperty.Register<ScrollingBackground, bool>(nameof(IsInteractive), true);

    public static readonly StyledProperty<double> CardGapProperty =
        AvaloniaProperty.Register<ScrollingBackground, double>(nameof(CardGap), 10);

    public static readonly StyledProperty<double> ImageOpacityProperty =
        AvaloniaProperty.Register<ScrollingBackground, double>(nameof(ImageOpacity), 0.14);

    public IEnumerable<ScrollingCardItem> Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public ICommand? CardCommand
    {
        get => GetValue(CardCommandProperty);
        set => SetValue(CardCommandProperty, value);
    }

    public bool IsInteractive
    {
        get => GetValue(IsInteractiveProperty);
        set => SetValue(IsInteractiveProperty, value);
    }

    public double CardGap
    {
        get => GetValue(CardGapProperty);
        set => SetValue(CardGapProperty, value);
    }

    public double ImageOpacity
    {
        get => GetValue(ImageOpacityProperty);
        set => SetValue(ImageOpacityProperty, value);
    }

    public ScrollingBackground()
    {
        InitializeComponent();
    }
}
