using System;
using System.Collections;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Metadata;

namespace FortnitePorting.Controls.Navigation.Sidebar;

public partial class SidebarItemsSource : AvaloniaObject, ISidebarItem
{
    [Content]
    [GeneratedStyledProperty]
    public partial IEnumerable? ItemsSource { get; set; }

    [GeneratedStyledProperty]
    public partial IDataTemplate? ItemTemplate { get; set; }

    [GeneratedStyledProperty(DefaultValue = false)]
    public partial bool CanReorder { get; set; }

    public event EventHandler? ItemsChanged;

    static SidebarItemsSource()
    {
        ItemsSourceProperty.Changed.AddClassHandler<SidebarItemsSource>((x, e) => x.OnItemsSourceChanged(e));
        ItemTemplateProperty.Changed.AddClassHandler<SidebarItemsSource>((x, e) => x.OnItemTemplateChanged(e));
    }

    private void OnItemsSourceChanged(AvaloniaPropertyChangedEventArgs e)
    {
        if (e.OldValue is INotifyCollectionChanged oldCollection)
        {
            oldCollection.CollectionChanged -= OnCollectionChanged;
        }

        if (e.NewValue is INotifyCollectionChanged newCollection)
        {
            newCollection.CollectionChanged += OnCollectionChanged;
        }

        ItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnItemTemplateChanged(AvaloniaPropertyChangedEventArgs e)
    {
        ItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ItemsChanged?.Invoke(this, EventArgs.Empty);
    }
}