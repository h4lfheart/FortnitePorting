using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;

namespace FortnitePorting.Controls.Navigation.Sidebar;

public partial class SidebarItemButton : UserControl, ISidebarItem
{
    [GeneratedDirectProperty]
    public partial string Text { get; set; }

    [GeneratedDirectProperty]
    public partial MaterialIconKind? Icon { get; set; }

    [GeneratedDirectProperty]
    public partial Bitmap? IconBitmap { get; set; }

    [GeneratedDirectProperty]
    public partial bool IsSelectable { get; set; }

    [GeneratedDirectProperty]
    public partial Control? Footer { get; set; }

    [GeneratedDirectProperty]
    public partial int NotificationCount { get; set; }

    [GeneratedDirectProperty]
    public partial bool IsExpanded { get; set; }

    [GeneratedDirectProperty]
    public partial bool HasItems { get; set; }

    [GeneratedDirectProperty]
    public partial MaterialIconKind ChevronIcon { get; set; }

    [GeneratedStyledProperty(DefaultValue = false)]
    public partial bool IsSelected { get; set; }

    [GeneratedStyledProperty(DefaultValue = false)]
    public partial bool IsDragOver { get; set; }

    [GeneratedStyledProperty(DefaultValue = false)]
    public partial bool CanReorder { get; set; }

    public ObservableCollection<ISidebarItem> Items { get; } = [];
    
    public readonly RoutedEvent<RoutedEventArgs> ItemPressedEvent =
        RoutedEvent.Register<Sidebar, RoutedEventArgs>(
            nameof(ItemPressed),
            RoutingStrategies.Bubble);

    public event EventHandler ItemPressed
    {
        add => AddHandler(ItemPressedEvent, value);
        remove => RemoveHandler(ItemPressedEvent, value);
    }

    public bool ShouldShowIcon => IconBitmap is not null || Icon is not null;

    private static readonly DataFormat<string> SidebarItemFormat = DataFormat.CreateStringApplicationFormat("FortnitePorting.SidebarItemButton");
    private static SidebarItemButton? _draggedButton;

    private Vector2? _dragStartPoint;
    private PointerPressedEventArgs? _dragPressArgs;
    private const double DragThreshold = 25.0;

    public SidebarItemButton()
    {
        IsSelectable = true;
        ChevronIcon = MaterialIconKind.ChevronRight;
        InitializeComponent();
        
        DragDrop.SetAllowDrop(this, true);
        
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        
        AddHandler(DragDrop.DragEnterEvent, OnDragEnter);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);

        Items.CollectionChanged += OnItemsCollectionChanged;
        this.GetObservable(IsExpandedProperty).Subscribe(expanded =>
            ChevronIcon = expanded ? MaterialIconKind.ChevronDown : MaterialIconKind.ChevronRight);
    }
    
    public SidebarItemButton(string text = "", MaterialIconKind icon = MaterialIconKind.Palette, Bitmap? iconBitmap = null, object? tag = null) : this()
    {
        Text = text;
        Icon = icon;
        IconBitmap = iconBitmap;
        Tag = tag;
    }

    public void RaiseSelected()
    {
        var args = new RoutedEventArgs
        {
            RoutedEvent = ItemPressedEvent,
            Source = this
        };
        
        RaiseEvent(args);
    }

    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;

    private void OnChevronPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        HasItems = Items.Count > 0;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!CanReorder) return;
        
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            var point = e.GetPosition(this);
            _dragStartPoint = new Vector2((float)point.X, (float)point.Y);
            _dragPressArgs = e;
        }
    }

    private async void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!CanReorder) return;
        
        if (_dragStartPoint.HasValue && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            var currentPoint = e.GetPosition(this);
            var diff = new Vector2(
                (float)(currentPoint.X - _dragStartPoint.Value.X),
                (float)(currentPoint.Y - _dragStartPoint.Value.Y)
            );

            if (diff.Length() > DragThreshold && _dragPressArgs is { } pressArgs)
            {
                var data = new DataTransfer();
                data.Add(DataTransferItem.Create(SidebarItemFormat, nameof(SidebarItemButton)));

                _draggedButton = this;
                try
                {
                    await DragDrop.DoDragDropAsync(pressArgs, data, DragDropEffects.Move);
                }
                finally
                {
                    _draggedButton = null;
                    _dragStartPoint = null;
                    _dragPressArgs = null;
                }
            }
        }
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragStartPoint = null;
        _dragPressArgs = null;
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (!CanReorder) return;
        
        if (e.DataTransfer.Contains(SidebarItemFormat))
        {
            var sourceButton = _draggedButton;
            if (sourceButton != this && sourceButton?.CanReorder == true)
            {
                e.DragEffects = DragDropEffects.Move;
                IsDragOver = true;
            }
            else
            {
                e.DragEffects = DragDropEffects.None;
            }
        }
        
        e.Handled = true;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (!CanReorder) return;
        
        if (e.DataTransfer.Contains(SidebarItemFormat))
        {
            var sourceButton = _draggedButton;
            if (sourceButton != this && sourceButton?.CanReorder == true)
            {
                e.DragEffects = DragDropEffects.Move;
            }
            else
            {
                e.DragEffects = DragDropEffects.None;
            }
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
        
        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        IsDragOver = false;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        IsDragOver = false;
        
        if (!CanReorder) return;
        
        if (e.DataTransfer.Contains(SidebarItemFormat))
        {
            if (_draggedButton is { CanReorder: true } sourceButton && sourceButton != this)
            {
                RaiseEvent(new SidebarItemDragDropEventArgs(sourceButton, this)
                {
                    RoutedEvent = Sidebar.ItemDragDropEvent
                });
            }
        }
        
        e.Handled = true;
    }
}
