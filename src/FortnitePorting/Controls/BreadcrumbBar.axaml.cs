using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Material.Icons;
using Material.Icons.Avalonia;

namespace FortnitePorting.Controls;

public sealed class BreadcrumbBarItemClickedEventArgs(object item, int index) : EventArgs
{
    public object Item { get; } = item;
    public int Index { get; } = index;
}

public partial class BreadcrumbBar : UserControl
{
    [GeneratedStyledProperty]
    public partial IEnumerable? ItemsSource { get; set; }

    [GeneratedStyledProperty]
    public partial IDataTemplate? ItemTemplate { get; set; }

    public event EventHandler<BreadcrumbBarItemClickedEventArgs>? ItemClicked;

    private CompositeDisposable? _subscriptions;

    public BreadcrumbBar()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        _subscriptions?.Dispose();
        _subscriptions = [];

        var itemsChanged = this.GetObservable(ItemsSourceProperty)
            .Select(source => source is INotifyCollectionChanged observable
                ? Observable.FromEventPattern<NotifyCollectionChangedEventHandler, NotifyCollectionChangedEventArgs>(
                        h => observable.CollectionChanged += h,
                        h => observable.CollectionChanged -= h)
                    .Select(_ => Unit.Default)
                    .StartWith(Unit.Default)
                : Observable.Return(Unit.Default))
            .Switch();

        var templateChanged = this.GetObservable(ItemTemplateProperty)
            .Select(_ => Unit.Default);

        var widthChanged = this.GetObservable(BoundsProperty)
            .Select(bounds => Math.Round(bounds.Width))
            .DistinctUntilChanged()
            .Select(_ => Unit.Default);

        Observable.Merge(itemsChanged, templateChanged, widthChanged)
            .Subscribe(_ => RebuildVisuals())
            .DisposeWith(_subscriptions);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        _subscriptions?.Dispose();
        _subscriptions = null;
    }

    private void RebuildVisuals()
    {
        if (PART_ItemsPanel is null) return;

        PART_ItemsPanel.Children.Clear();

        var items = ItemsSource?.Cast<object?>().Where(x => x is not null).Cast<object>().ToList();
        if (items is null || items.Count == 0) return;

        var entries = new List<(Button Button, Control? Chevron)>(items.Count);

        for (var i = 0; i < items.Count; i++)
        {
            var isLast = i == items.Count - 1;
            var button = CreateItemButton(items[i], i, isLast);
            var chevron = isLast ? null : CreateChevron();
            entries.Add((button, chevron));

            PART_ItemsPanel.Children.Add(button);
            if (chevron is not null)
                PART_ItemsPanel.Children.Add(chevron);
        }

        var availableWidth = Bounds.Width;
        var hiddenCount = 0;

        if (availableWidth > 0 && items.Count > 1)
        {
            var widths = new double[entries.Count];
            var totalWidth = 0d;

            for (var i = 0; i < entries.Count; i++)
            {
                entries[i].Button.Measure(Size.Infinity);
                var width = entries[i].Button.DesiredSize.Width;

                if (entries[i].Chevron is { } chevron)
                {
                    chevron.Measure(Size.Infinity);
                    width += chevron.DesiredSize.Width;
                }

                widths[i] = width;
                totalWidth += width;
            }

            if (totalWidth > availableWidth)
            {
                const double ellipsisReserve = 48d;
                var remaining = totalWidth + ellipsisReserve;

                while (hiddenCount < items.Count - 1 && remaining > availableWidth)
                {
                    remaining -= widths[hiddenCount];
                    hiddenCount++;
                }
            }
        }

        if (hiddenCount > 0)
        {
            PART_ItemsPanel.Children.RemoveRange(0, hiddenCount * 2);
            PART_ItemsPanel.Children.Insert(0, CreateChevron());
            PART_ItemsPanel.Children.Insert(0, CreateEllipsisButton(items, hiddenCount));
        }
    }

    private Button CreateItemButton(object item, int index, bool isLast)
    {
        var button = new Button
        {
            Content = BuildItemContent(item),
            Classes = { "BreadcrumbItemButton" }
        };

        if (isLast)
            button.Classes.Add("Current");

        button.Click += (_, _) => ItemClicked?.Invoke(this, new BreadcrumbBarItemClickedEventArgs(item, index));
        return button;
    }

    private Button CreateEllipsisButton(IReadOnlyList<object> items, int hiddenCount)
    {
        var flyout = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft
        };

        for (var i = hiddenCount - 1; i >= 0; i--)
        {
            var item = items[i];
            var index = i;
            var menuItem = new MenuItem { Header = BuildItemContent(item) };
            menuItem.Click += (_, _) => ItemClicked?.Invoke(this, new BreadcrumbBarItemClickedEventArgs(item, index));
            flyout.Items.Add(menuItem);
        }

        return new Button
        {
            Content = new MaterialIcon
            {
                Kind = MaterialIconKind.DotsHorizontal,
                Width = 16,
                Height = 16
            },
            Classes = { "BreadcrumbItemButton" },
            Flyout = flyout
        };
    }

    private object BuildItemContent(object item)
    {
        if (ItemTemplate is not null && ItemTemplate.Match(item))
        {
            var built = ItemTemplate.Build(item);
            if (built is not null)
            {
                built.DataContext = item;
                return built;
            }
        }

        return new TextBlock
        {
            Text = item.ToString() ?? string.Empty,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static Control CreateChevron() => new MaterialIcon
    {
        Kind = MaterialIconKind.ChevronRight,
        Width = 14,
        Height = 14,
        Opacity = 0.6,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(1, 0)
    };
}
