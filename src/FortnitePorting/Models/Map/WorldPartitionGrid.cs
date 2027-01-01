using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CUE4Parse.UE4.Objects.Core.Math;

namespace FortnitePorting.Models.Map;

public partial class WorldPartitionGrid(
    FBox cellBounds,
    MapProjection projection) : ObservableObject
{
    private static readonly SolidColorBrush UnselectedBrush = SolidColorBrush.Parse("#808080");
    private static readonly SolidColorBrush ExportingBrush = SolidColorBrush.Parse("#FFBA00");
    private static readonly SolidColorBrush FinishedBrush = SolidColorBrush.Parse("#00FF00");
    private static readonly SolidColorBrush WaitingBrush = SolidColorBrush.Parse("#FF0000");
    private static readonly SolidColorBrush SelectedBrush = SolidColorBrush.Parse("#00CFFF");

    [ObservableProperty, NotifyPropertyChangedFor(nameof(GridBrush))] private List<WorldPartitionGridMap> _maps = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(GridBrush))] private bool _isSelected;
    [ObservableProperty] private bool _isHighlighted;

    public FBox CellBounds { get; } = cellBounds;
    public MapProjection Projection { get; } = projection;
    public Rect CanvasRect { get; private set; }
    public HashSet<string> POITags { get; } = new(StringComparer.OrdinalIgnoreCase);

    public EWorldPartitionGridMapStatus Status
    {
        get
        {
            if (Maps.Any(map => map.Status is EWorldPartitionGridMapStatus.Exporting)) return EWorldPartitionGridMapStatus.Exporting;
            if (Maps.Count > 0 && Maps.All(map => map.Status is EWorldPartitionGridMapStatus.Finished)) return EWorldPartitionGridMapStatus.Finished;
            if (Maps.Any(map => map.Status is EWorldPartitionGridMapStatus.Waiting)) return EWorldPartitionGridMapStatus.Waiting;

            return EWorldPartitionGridMapStatus.None;
        }
    }

    public SolidColorBrush GridBrush => !IsSelected
        ? UnselectedBrush
        : Status switch
        {
            EWorldPartitionGridMapStatus.Exporting => ExportingBrush,
            EWorldPartitionGridMapStatus.Finished => FinishedBrush,
            EWorldPartitionGridMapStatus.Waiting => WaitingBrush,
            _ => SelectedBrush,
        };

    public void UpdateCanvasBounds(double mapWidth, double mapHeight)
    {
        var rect = Projection.WorldBoundsToUVRect(CellBounds);
        CanvasRect = new Rect(
            rect.MinU * mapWidth,
            rect.MinV * mapHeight,
            Math.Max(1, rect.WidthU * mapWidth),
            Math.Max(1, rect.HeightV * mapHeight));
    }

    public void AddMap(string path)
    {
        var map = new WorldPartitionGridMap(path);
        map.StatusChanged += (_, _) => OnPropertyChanged(nameof(GridBrush));
        Maps.Add(map);
    }
}
