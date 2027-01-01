using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CUE4Parse_Conversion.Textures;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Assets.Objects.Properties;
using CUE4Parse.UE4.Objects.Core.Math;
using CUE4Parse.UE4.Objects.Engine;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse.Utils;
using DynamicData;
using FortnitePorting.Exporting.Models;
using Material.Icons;

namespace FortnitePorting.Models.Map;

public partial class WorldPartitionMap : ObservableObject
{
    private const double MinValidCellSize = 100.0;
    private const double SmallestTierTolerance = 1.25;

    [ObservableProperty] private MapInfo _mapInfo;
    [ObservableProperty] private Bitmap? _mapBitmap;
    [ObservableProperty] private Bitmap? _maskBitmap;
    [ObservableProperty] private string _worldName = string.Empty;
    [ObservableProperty] private bool _dataLoaded;
    [ObservableProperty] private bool _worldFlagsActors = true;
    [ObservableProperty] private bool _worldFlagsInstancedFoliage = true;
    [ObservableProperty] private bool _worldFlagsHLODs;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanExport))]
    private EMapTerrainMode _terrainMode = EMapTerrainMode.Selected;
    [ObservableProperty] private bool _isExporting;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ExportProgressText))] private int _exportProgress;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ExportProgressText))] private int _exportTotal = 1;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SelectedCellIDsIcon))] private bool _showSelectedCellIDs;
    [ObservableProperty] private ObservableCollection<WorldPartitionGridMap> _selectedMaps = [];
    [ObservableProperty] private ObservableCollection<WorldPartitionGrid> _grids = [];
    [ObservableProperty] private IReadOnlyList<MapPOI> _pOIs = [];
    [ObservableProperty] private bool _showPOIs = true;
    [ObservableProperty] private bool _showGrids = true;

    public bool IsSupportedDisplayMap { get; private set; } = true;
    public EMapCategory Category { get; private set; } = EMapCategory.BattleRoyale;
    public bool CanExport => SelectedMaps.Count > 0 || TerrainMode is EMapTerrainMode.FullMap;
    public bool HasSelection => SelectedMaps.Count > 0;
    public MaterialIconKind SelectedCellIDsIcon => ShowSelectedCellIDs ? MaterialIconKind.ChevronUp : MaterialIconKind.ChevronDown;
    public string ExportProgressText => $"{ExportProgress} / {ExportTotal}";
    public string SelectionTitle
    {
        get
        {
            var count = Grids.Count(g => g.IsSelected);
            return $"{count} Selected {(count == 1 ? "Grid" : "Grids")}";
        }
    }

    public string SelectionSubtitle => $"{SelectedMaps.Count} Streaming {(SelectedMaps.Count == 1 ? "Cell" : "Cells")}";

    private readonly List<WorldPartitionCellEntry> _allStreamingCells = [];
    private MapProjection? _projection;
    private MapPOI? _hoveredPOI;
    private double _overlayWidth;
    private double _overlayHeight;
    private UWorld? _world;
    private ULevel? _level;
    private ExportDataMeta? _exportMeta;

    public WorldPartitionMap(MapInfo info)
    {
        MapInfo = info;
        SelectedMaps.CollectionChanged += OnSelectedMapsChanged;
    }

    private void OnSelectedMapsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (SelectedMaps.Count == 0)
            ShowSelectedCellIDs = false;

        OnPropertyChanged(nameof(CanExport));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionTitle));
        OnPropertyChanged(nameof(SelectionSubtitle));
    }

    public void Detach()
    {
        _world = null;
        _level = null;
        _allStreamingCells.Clear();
        _projection = null;
        _hoveredPOI = null;
        POIs = [];
        MapBitmap?.Dispose();
        MaskBitmap?.Dispose();
        MapBitmap = null;
        MaskBitmap = null;
    }

    public void UpdateOverlaySizes(double width, double height)
    {
        if (width <= 0 || height <= 0) return;

        _overlayWidth = width;
        _overlayHeight = height;

        foreach (var grid in Grids)
            grid.UpdateCanvasBounds(width, height);

        foreach (var poi in POIs)
            poi.UpdateCanvasPosition(width, height);
    }

    public void SetGridSelection(WorldPartitionGrid grid, bool isSelected)
    {
        if (grid.IsSelected == isSelected) return;

        grid.IsSelected = isSelected;

        if (isSelected)
        {
            SelectedMaps.AddRange(grid.Maps);
        }
        else
        {
            foreach (var map in grid.Maps)
                SelectedMaps.Remove(map);
        }
    }

    public void SetHoveredPOI(MapPOI? poi)
    {
        if (ReferenceEquals(_hoveredPOI, poi)) return;

        if (_hoveredPOI is not null)
            _hoveredPOI.IsHovered = false;

        _hoveredPOI = poi;

        if (_hoveredPOI is not null)
            _hoveredPOI.IsHovered = true;

        foreach (var grid in Grids)
            grid.IsHighlighted = poi is not null && grid.POITags.Contains(poi.Tag);
    }

    public void TogglePOISelection(MapPOI poi)
    {
        var poiGrids = Grids.Where(g => g.POITags.Contains(poi.Tag)).ToList();
        if (poiGrids.Count == 0) return;

        var deselectAll = poiGrids.All(g => g.IsSelected);
        if (deselectAll)
        {
            var otherSelectedPOITags = POIs
                .Where(other => other.HasRegion && !other.Tag.Equals(poi.Tag, StringComparison.OrdinalIgnoreCase))
                .Where(other =>
                {
                    var otherGrids = Grids.Where(g => g.POITags.Contains(other.Tag)).ToList();
                    return otherGrids.Count > 0 && otherGrids.All(g => g.IsSelected);
                })
                .Select(other => other.Tag)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var exclusiveGrids = poiGrids
                .Where(grid => !grid.POITags.Any(otherSelectedPOITags.Contains))
                .ToList();
            var targetGrids = exclusiveGrids.Count > 0 ? exclusiveGrids : poiGrids;

            foreach (var grid in targetGrids)
                SetGridSelection(grid, false);
        }
        else
        {
            foreach (var grid in poiGrids)
                SetGridSelection(grid, true);
        }
    }

    public async Task Load()
    {
        Grids = [];
        POIs = [];
        _projection = null;
        _hoveredPOI = null;
        _allStreamingCells.Clear();
        IsSupportedDisplayMap = true;

        WorldName = MapInfo.MapPath.SubstringAfterLast("/");

        var mapUIData = await LoadMapUIDataAsync();
        if (!MapInfo.IsNonDisplay && _hasMapUIRegistry && mapUIData is null)
        {
            IsSupportedDisplayMap = false;
            return;
        }

        if (!MapInfo.IsNonDisplay)
        {
            var maskTexture = await UEParse.Provider.SafeLoadPackageObjectAsync<UTexture2D>(MapInfo.UseMask ? MapInfo.MaskPath : "FortniteGame/Content/Global/Textures/Default/Blanks/T_White");
            maskTexture ??= await UEParse.Provider.SafeLoadPackageObjectAsync<UTexture2D>("FortniteGame/Content/Global/Textures/Default/Blanks/T_White");
            MaskBitmap = maskTexture?.Decode()?.ToSkBitmap().ToOpacityMask().ToWriteableBitmap();

            var mapTexture = mapUIData is not null
                ? await LoadMinimapTextureAsync(mapUIData)
                : null;
            mapTexture ??= await UEParse.Provider.SafeLoadPackageObjectAsync<UTexture2D>(MapInfo.MinimapPath);
            MapBitmap = mapTexture?.Decode()?.ToWriteableBitmap();
        }

        _world = await UEParse.Provider.SafeLoadPackageObjectAsync<UWorld>(MapInfo.MapPath);
        if (_world is null) return;

        _level = await _world.PersistentLevel.LoadAsync<ULevel>();
        if (_level is null) return;

        await LoadMetadataAsync(mapUIData);
        Category = ResolveCategory(mapUIData);

        if (_level.GetOrDefault<UObject>("WorldSettings") is { } worldSettings
            && worldSettings.GetOrDefault<UObject>("WorldPartition") is { } worldPartition
            && worldPartition.GetOrDefault<UObject>("RuntimeHash") is { } worldPartitionRuntimeHash)
        {
            await CollectRuntimeHashCellsAsync(worldPartitionRuntimeHash);
        }

        var streamingObjectFiles = UEParse.Provider.Files
            .Where(kvp => kvp.Key.Contains($"{_world.Name}/_Generated_/StreamingObject", StringComparison.OrdinalIgnoreCase));
        foreach (var (_, streamingObjectFile) in streamingObjectFiles)
        {
            var streamingObjectPackage = await UEParse.Provider.LoadPackageAsync(streamingObjectFile);
            var streamingObjectRuntimeHash = streamingObjectPackage.GetExportOrNull("RuntimeHashExternalStreamingObjectBase", StringComparison.OrdinalIgnoreCase);
            if (streamingObjectRuntimeHash is null) continue;

            await CollectRuntimeHashCellsAsync(streamingObjectRuntimeHash);
        }

        BuildGrids();
        if (mapUIData is not null)
            await AssignPOIRegionsAsync(mapUIData);

        DataLoaded = true;
    }

    [RelayCommand]
    public void ClearSelectedMaps()
    {
        Grids.ForEach(grid => grid.IsSelected = false);
        SelectedMaps.Clear();
        ShowSelectedCellIDs = false;
    }

    [RelayCommand]
    public void SelectAllMaps()
    {
        SelectedMaps.Clear();
        Grids.ForEach(grid => grid.IsSelected = true);
        SelectedMaps.AddRange(Grids.SelectMany(x => x.Maps));
    }

    [RelayCommand]
    public void InvertSelection()
    {
        var mapsToAdd = new List<WorldPartitionGridMap>();
        foreach (var grid in Grids)
        {
            grid.IsSelected = !grid.IsSelected;
            if (grid.IsSelected)
                mapsToAdd.AddRange(grid.Maps);
        }

        SelectedMaps.Clear();
        if (mapsToAdd.Count > 0)
            SelectedMaps.AddRange(mapsToAdd);
    }

    [RelayCommand]
    public async Task Refresh()
    {
        Grids.Clear();
        ClearSelectedMaps();
        await Load();
    }

    private async Task CollectRuntimeHashCellsAsync(UObject runtimeHash)
    {
        var cellToStreamingData = runtimeHash.GetOrDefault<UScriptMap?>("CellToStreamingData");
        foreach (var streamingData in runtimeHash.GetOrDefault("RuntimeStreamingData", Array.Empty<FStructFallback>()))
        {
            var cells = new List<FPackageIndex>();
            cells.AddRange(streamingData.GetOrDefault("SpatiallyLoadedCells", Array.Empty<FPackageIndex>()));
            cells.AddRange(streamingData.GetOrDefault("NonSpatiallyLoadedCells", Array.Empty<FPackageIndex>()));

            foreach (var cell in cells)
            {
                var gridCell = await cell.LoadAsync();
                if (gridCell is null) continue;

                var runtimeCellData = gridCell.Get<UObject>("RuntimeCellData");
                var gridName = runtimeCellData.GetOrDefault<FName>("GridName").Text ?? string.Empty;
                var isSpatiallyLoaded = gridCell.GetOrDefault("bIsSpatiallyLoaded", true);
                var cellBounds = runtimeCellData.GetOrDefault<StructProperty?>("CellBounds")?.GetValue<FBox>();

                FSoftObjectPath? worldAssetPath = null;
                if (gridCell.GetOrDefault<UObject?>("LevelStreaming") is { } levelStreamingObject)
                {
                    worldAssetPath = levelStreamingObject.Get<FSoftObjectPath>("WorldAsset");
                }

                if (worldAssetPath is null && cellToStreamingData is not null)
                {
                    var (_, worldDataProperty) = cellToStreamingData.Properties.FirstOrDefault(prop =>
                        prop.Key.GetValue<FName?>()?.Text?.Equals(gridCell.Name, StringComparison.OrdinalIgnoreCase) ?? false);

                    var worldData = worldDataProperty?.GetValue<FStructFallback>();
                    worldAssetPath = worldData?.GetOrDefault<FSoftObjectPath>("WorldAsset");
                }

                if (worldAssetPath is not { } worldAsset) continue;

                _allStreamingCells.Add(new WorldPartitionCellEntry(
                    worldAsset.AssetPathName.Text,
                    cellBounds,
                    gridName,
                    isSpatiallyLoaded));
            }
        }

        foreach (var streamingGrid in runtimeHash.GetOrDefault("StreamingGrids", Array.Empty<FStructFallback>()))
        {
            var gridName = streamingGrid.GetOrDefault<FName>("GridName").Text ?? string.Empty;
            foreach (var gridLevel in streamingGrid.GetOrDefault("GridLevels", Array.Empty<FStructFallback>()))
            foreach (var layerCell in gridLevel.GetOrDefault("LayerCells", Array.Empty<FStructFallback>()))
            foreach (var gridCell in layerCell.GetOrDefault("GridCells", Array.Empty<UObject>()))
            {
                var levelStreaming = gridCell.GetOrDefault<UObject?>("LevelStreaming");
                if (levelStreaming is null) continue;

                var worldAsset = levelStreaming.Get<FSoftObjectPath>("WorldAsset");
                var runtimeCellData = gridCell.Get<UObject>("RuntimeCellData");
                var cellBounds = runtimeCellData.GetOrDefault<StructProperty?>("CellBounds")?.GetValue<FBox>();
                var isSpatiallyLoaded = gridCell.GetOrDefault("bIsSpatiallyLoaded", true);

                _allStreamingCells.Add(new WorldPartitionCellEntry(
                    worldAsset.AssetPathName.Text,
                    cellBounds,
                    gridName,
                    isSpatiallyLoaded));
            }
        }
    }

    private void BuildGrids()
    {
        if (_projection is null) return;

        var sizedCells = _allStreamingCells
            .Where(c => c.IsSpatiallyLoaded && c.CellBounds is { IsValid: 1 })
            .Select(c =>
            {
                var bounds = c.CellBounds!.Value;
                var size = Math.Max(Math.Abs(bounds.Max.X - bounds.Min.X), Math.Abs(bounds.Max.Y - bounds.Min.Y));
                return (Cell: c, Bounds: bounds, Size: size);
            })
            .Where(x => x.Size >= MinValidCellSize)
            .ToList();

        if (sizedCells.Count == 0) return;

        var maxAllowedSize = sizedCells.Min(x => x.Size) * SmallestTierTolerance;
        var newGrids = new List<WorldPartitionGrid>();
        var gridsByBounds = new Dictionary<(int MinX, int MinY, int MaxX, int MaxY), WorldPartitionGrid>();

        foreach (var (cell, bounds, size) in sizedCells)
        {
            if (size > maxAllowedSize) continue;

            var key = QuantizeBounds2D(bounds);
            if (!gridsByBounds.TryGetValue(key, out var targetGrid))
            {
                targetGrid = new WorldPartitionGrid(bounds, _projection);
                gridsByBounds[key] = targetGrid;
                newGrids.Add(targetGrid);
            }

            targetGrid.AddMap(cell.WorldAssetPath);
        }

        Grids = [.. newGrids];

        var targetWidth = _overlayWidth > 0 ? _overlayWidth : MapBitmap?.PixelSize.Width ?? 0;
        var targetHeight = _overlayHeight > 0 ? _overlayHeight : MapBitmap?.PixelSize.Height ?? 0;
        if (targetWidth > 0 && targetHeight > 0)
            UpdateOverlaySizes(targetWidth, targetHeight);
    }

    private static (int MinX, int MinY, int MaxX, int MaxY) QuantizeBounds2D(FBox bounds)
    {
        return (
            (int)Math.Round(bounds.Min.X),
            (int)Math.Round(bounds.Min.Y),
            (int)Math.Round(bounds.Max.X),
            (int)Math.Round(bounds.Max.Y)
        );
    }
}

internal sealed record WorldPartitionCellEntry(
    string WorldAssetPath,
    FBox? CellBounds,
    string GridName,
    bool IsSpatiallyLoaded);

public enum EMapTerrainMode
{
    [Description("None")]
    [Icon(MaterialIconKind.Close)]
    None,

    [Description("Selected Grids")]
    [Icon(MaterialIconKind.Grid)]
    Selected,

    [Description("Full Map")]
    [Icon(MaterialIconKind.Terrain)]
    FullMap
}

public enum EMapCategory
{
    BattleRoyale,
    ReloadBlitz,
    Other
}
