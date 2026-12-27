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
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Lucdem.Avalonia.SourceGenerators.Attributes;
using Material.Icons;
using Material.Icons.Avalonia;

namespace FortnitePorting.Controls;

public sealed class TabBarCloseRequestedEventArgs(object item) : EventArgs
{
    public object Item { get; } = item;
}

public partial class TabBar : UserControl
{
    [AvaStyledProperty] private IEnumerable? _itemsSource;
    [AvaStyledProperty] private IDataTemplate? _itemTemplate;

    public static readonly StyledProperty<object?> SelectedItemProperty =
        AvaloniaProperty.Register<TabBar, object?>(nameof(SelectedItem), defaultBindingMode: BindingMode.TwoWay);

    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public event EventHandler<TabBarCloseRequestedEventArgs>? TabCloseRequested;
    public event EventHandler<object?>? SelectionChanged;

    private readonly List<(object Item, Border Pill)> _tabs = [];
    private CompositeDisposable? _subscriptions;

    public TabBar()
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

        Observable.Merge(itemsChanged, templateChanged)
            .Subscribe(_ => RebuildTabs())
            .DisposeWith(_subscriptions);

        this.GetObservable(SelectedItemProperty)
            .Subscribe(selected =>
            {
                UpdateSelectionState(selected);
                SelectionChanged?.Invoke(this, selected);
            })
            .DisposeWith(_subscriptions);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        _subscriptions?.Dispose();
        _subscriptions = null;
    }

    private void RebuildTabs()
    {
        if (PART_TabsPanel is null) return;

        PART_TabsPanel.Children.Clear();
        _tabs.Clear();

        var items = ItemsSource?.Cast<object?>().Where(x => x is not null).Cast<object>().ToList();
        if (items is null || items.Count == 0) return;

        foreach (var item in items)
        {
            var pill = CreateTabPill(item);
            _tabs.Add((item, pill));
            PART_TabsPanel.Children.Add(pill);
        }

        UpdateSelectionState(SelectedItem);
    }

    private Border CreateTabPill(object item)
    {
        var closeButton = new Button
        {
            Content = new MaterialIcon
            {
                Kind = MaterialIconKind.Close,
                Width = 13,
                Height = 13
            },
            Classes = { "TabBarCloseButton" }
        };

        closeButton.Click += (_, e) =>
        {
            e.Handled = true;
            TabCloseRequested?.Invoke(this, new TabBarCloseRequestedEventArgs(item));
        };

        var header = BuildHeaderContent(item);

        var contentPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { header, closeButton }
        };

        var pill = new Border
        {
            Classes = { "TabBarPill" },
            Child = contentPanel
        };

        pill.PointerPressed += (_, e) =>
        {
            var props = e.GetCurrentPoint(pill).Properties;
            if (props.IsMiddleButtonPressed)
            {
                e.Handled = true;
                TabCloseRequested?.Invoke(this, new TabBarCloseRequestedEventArgs(item));
            }
            else if (props.IsLeftButtonPressed)
            {
                SelectedItem = item;
            }
        };

        return pill;
    }

    private Control BuildHeaderContent(object item)
    {
        if (ItemTemplate is not null && ItemTemplate.Match(item))
        {
            var built = ItemTemplate.Build(item);
            if (built is not null)
            {
                built.DataContext = item;
                built.VerticalAlignment = VerticalAlignment.Center;
                return built;
            }
        }

        return new TextBlock
        {
            Text = item.ToString() ?? string.Empty,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private void UpdateSelectionState(object? selected)
    {
        foreach (var (item, pill) in _tabs)
        {
            var isSelected = Equals(item, selected);
            pill.Classes.Set("Selected", isSelected);
        }
    }
}
