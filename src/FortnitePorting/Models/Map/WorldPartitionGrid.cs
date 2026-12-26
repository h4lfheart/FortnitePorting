using System;
using System.Collections.Generic;
using System.Linq;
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

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ToolTipNames))] private List<WorldPartitionGridMap> _maps = [];
    [ObservableProperty] private double _canvasLeft;
    [ObservableProperty] private double _canvasTop;
    [ObservableProperty] private double _canvasWidth;
    [ObservableProperty] private double _canvasHeight;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(GridBrush))] private bool _isSelected;

    public FBox CellBounds { get; } = cellBounds;
    public MapProjection Projection { get; } = projection;

    public string ToolTipNames => string.Join("\n", Maps.Select(map => map.Name));

    public SolidColorBrush GridBrush
    {
        get
        {
            if (!IsSelected) return UnselectedBrush;
            if (Maps.Any(map => map.Status is EWorldPartitionGridMapStatus.Exporting)) return ExportingBrush;
            if (Maps.Count > 0 && Maps.All(map => map.Status is EWorldPartitionGridMapStatus.Finished)) return FinishedBrush;
            if (Maps.Any(map => map.Status is EWorldPartitionGridMapStatus.Waiting)) return WaitingBrush;

            return SelectedBrush;
        }
    }

    public void UpdateCanvasBounds(double mapWidth, double mapHeight)
    {
        var rect = Projection.WorldBoundsToUVRect(CellBounds);
        CanvasLeft = rect.MinU * mapWidth;
        CanvasTop = rect.MinV * mapHeight;
        CanvasWidth = Math.Max(1, rect.WidthU * mapWidth);
        CanvasHeight = Math.Max(1, rect.HeightV * mapHeight);
    }

    public void AddMap(string path)
    {
        var map = new WorldPartitionGridMap(path);
        map.StatusChanged += (_, _) => OnPropertyChanged(nameof(GridBrush));
        Maps.Add(map);
    }
}
