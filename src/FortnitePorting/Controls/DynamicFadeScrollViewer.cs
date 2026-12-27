using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Metadata;

namespace FortnitePorting.Controls;

public partial class DynamicFadeScrollViewer : TemplatedControl
{
    public static readonly RoutedEvent<ScrollChangedEventArgs> ScrollChangedEvent =
        RoutedEvent.Register<DynamicFadeScrollViewer, ScrollChangedEventArgs>(
            nameof(ScrollChanged),
            RoutingStrategies.Bubble);

    [GeneratedStyledProperty(DefaultValue = 25.0)]
    public partial double FadeThreshold { get; set; }

    [GeneratedStyledProperty(DefaultValue = 0.05)]
    public partial double FadePercentage { get; set; }

    [Content]
    [GeneratedStyledProperty]
    public partial object? Content { get; set; }

    [GeneratedStyledProperty(AddOwnerFrom = typeof(ScrollViewer))]
    public partial ScrollBarVisibility HorizontalScrollBarVisibility { get; set; }

    [GeneratedStyledProperty(AddOwnerFrom = typeof(ScrollViewer))]
    public partial ScrollBarVisibility VerticalScrollBarVisibility { get; set; }

    public event EventHandler<ScrollChangedEventArgs>? ScrollChanged
    {
        add => AddHandler(ScrollChangedEvent, value);
        remove => RemoveHandler(ScrollChangedEvent, value);
    }

    public ScrollViewer? ScrollViewer;

    private bool _showTopFade;
    private bool _showBottomFade;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (ScrollViewer != null)
        {
            ScrollViewer.ScrollChanged -= OnScrollChanged;
        }

        ScrollViewer = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer");

        if (ScrollViewer != null)
        {
            ScrollViewer.ScrollChanged += OnScrollChanged;
        }
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (ScrollViewer == null) return;

        var distanceFromTop = ScrollViewer.Offset.Y;
        var distanceFromBottom = ScrollViewer.Extent.Height - ScrollViewer.Viewport.Height - ScrollViewer.Offset.Y;

        var shouldShowTopFade = distanceFromTop > FadeThreshold;
        var shouldShowBottomFade = distanceFromBottom > FadeThreshold;

        if (shouldShowTopFade != _showTopFade || shouldShowBottomFade != _showBottomFade)
        {
            _showTopFade = shouldShowTopFade;
            _showBottomFade = shouldShowBottomFade;
            UpdateOpacityMask();
        }

        var newArgs = new ScrollChangedEventArgs(
            e.OffsetDelta,
            e.ExtentDelta,
            e.ViewportDelta);
        
        newArgs.RoutedEvent = ScrollChangedEvent;
        newArgs.Source = this;
        
        RaiseEvent(newArgs);
    }

    private void UpdateOpacityMask()
    {
        if (ScrollViewer == null) return;

        var gradientBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative)
        };

        if (_showTopFade)
        {
            gradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0));
            gradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), FadePercentage));
        }
        else
        {
            gradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 0));
        }

        if (_showBottomFade)
        {
            gradientBrush.GradientStops.Add(
                new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 1 - FadePercentage));
            gradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1));
        }
        else
        {
            gradientBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 1));
        }

        ScrollViewer.OpacityMask = gradientBrush;
    }

    public void ScrollToEnd()
    {
        ScrollViewer?.ScrollToEnd();
    }

    public Vector Offset
    {
        get => ScrollViewer?.Offset ?? default;
        set
        {
            ScrollViewer?.Offset = value;
        }
    }
    
    public Size Extent => ScrollViewer?.Extent ?? default;
    public Size Viewport => ScrollViewer?.Viewport ?? default;
}