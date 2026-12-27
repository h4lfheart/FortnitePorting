using CommunityToolkit.Mvvm.Input;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Actor;
using CUE4Parse.UE4.Assets.Exports.Component;
using CUE4Parse.UE4.Objects.Core.Math;
using CUE4Parse.UE4.Objects.Engine;

namespace FortnitePorting.Models.Map;

public partial class WorldPartitionMap
{
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task Export()
    {
        if (IsExporting) return;

        _exportMeta = AppSettings.ExportSettings.CreateExportMeta(MapVM.ExportLocation);
        IsExporting = true;

        try
        {
            var exportLandscape = TerrainMode is not EMapTerrainMode.None;
            var includeMainLevel = TerrainMode is EMapTerrainMode.FullMap;

            _exportMeta.WorldFlags = 0;
            if (WorldFlagsActors) _exportMeta.WorldFlags |= EWorldFlags.Actors;
            if (WorldFlagsInstancedFoliage) _exportMeta.WorldFlags |= EWorldFlags.InstancedFoliage;
            if (exportLandscape) _exportMeta.WorldFlags |= EWorldFlags.Landscape;
            if (WorldFlagsHLODs) _exportMeta.WorldFlags |= EWorldFlags.HLODs;

            SelectedMaps.ForEach(map => map.Status = EWorldPartitionGridMapStatus.Waiting);

            var mapsToExport = SelectedMaps.ToList();
            var existingPaths = new HashSet<string>(mapsToExport.Select(m => m.Path), StringComparer.OrdinalIgnoreCase);

            if (includeMainLevel && existingPaths.Add(MapInfo.MapPath))
                mapsToExport.Add(new WorldPartitionGridMap(MapInfo.MapPath) { Status = EWorldPartitionGridMapStatus.Waiting });

            var selectedBounds = Grids
                .Where(g => g.IsSelected)
                .Select(g => g.CellBounds)
                .ToList();

            if (exportLandscape && !includeMainLevel && _allStreamingCells.Count > 0 && selectedBounds.Count > 0)
            {
                foreach (var cell in _allStreamingCells)
                {
                    if (cell.CellBounds is not { IsValid: 1 } cellBox) continue;
                    if (existingPaths.Contains(cell.WorldAssetPath)) continue;

                    var isLandscapeCell = cell.GridName.Contains("Landscape", StringComparison.OrdinalIgnoreCase)
                                          || cell.WorldAssetPath.Contains("Landscape", StringComparison.OrdinalIgnoreCase);
                    if (!isLandscapeCell) continue;

                    if (!selectedBounds.Any(sb => BoundsIntersect2D(sb, cellBox))) continue;

                    existingPaths.Add(cell.WorldAssetPath);
                    mapsToExport.Add(new WorldPartitionGridMap(cell.WorldAssetPath) { Status = EWorldPartitionGridMapStatus.Waiting });
                }
            }

            var matchingProxies = exportLandscape && !includeMainLevel && _level is not null && selectedBounds.Count > 0
                ? await GetIntersectingLandscapeProxiesAsync(_level, selectedBounds)
                : [];

            ExportProgress = 0;
            ExportTotal = Math.Max(1, mapsToExport.Count + matchingProxies.Count);

            var exportedProperly = true;
            foreach (var map in mapsToExport)
            {
                map.Status = EWorldPartitionGridMapStatus.Exporting;

                var world = await UEParse.Provider.SafeLoadPackageObjectAsync<UWorld>(map.Path);
                if (world is null)
                {
                    ExportProgress++;
                    continue;
                }

                exportedProperly &= await Exporter.Export(world, EExportType.World, _exportMeta);
                ExportProgress++;

                if (_exportMeta.CancellationToken.IsCancellationRequested)
                {
                    exportedProperly = false;
                    break;
                }

                map.Status = EWorldPartitionGridMapStatus.Finished;
            }

            if (exportedProperly)
            {
                foreach (var proxy in matchingProxies)
                {
                    exportedProperly &= await Exporter.Export(proxy, EExportType.World, _exportMeta);
                    ExportProgress++;

                    if (_exportMeta.CancellationToken.IsCancellationRequested)
                    {
                        exportedProperly = false;
                        break;
                    }
                }
            }

            if (exportedProperly && SupaBase.IsLoggedIn)
            {
                await SupaBase.PostExports(
                    SelectedMaps
                        .Select(map => map.Path)
                );
            }

            SelectedMaps.ForEach(map => map.Status = EWorldPartitionGridMapStatus.None);
            if (exportedProperly)
                ClearSelectedMaps();
        }
        finally
        {
            _exportMeta?.Dispose();
            _exportMeta = null;
            IsExporting = false;
        }
    }

    [RelayCommand]
    public void CancelExport()
    {
        _exportMeta?.Cancel();
    }

    private static bool BoundsIntersect2D(FBox a, FBox b)
    {
        return a.Min.X < b.Max.X && a.Max.X > b.Min.X
               && a.Min.Y < b.Max.Y && a.Max.Y > b.Min.Y;
    }

    private static async Task<List<ALandscapeProxy>> GetIntersectingLandscapeProxiesAsync(ULevel level, List<FBox> selectedBounds)
    {
        var result = new List<ALandscapeProxy>();

        foreach (var actorLazy in level.Actors)
        {
            if (actorLazy is null || actorLazy.IsNull) continue;

            var className = actorLazy.ResolvedObject?.Class?.Name.Text;
            if (className is not null && !className.Equals("LandscapeStreamingProxy", StringComparison.OrdinalIgnoreCase))
                continue;

            var actor = await actorLazy.LoadAsync();
            if (actor is not ALandscapeProxy proxy || proxy.ExportType.Equals("Landscape", StringComparison.OrdinalIgnoreCase))
                continue;

            var proxyBounds = GetLandscapeProxyBounds2D(proxy);
            if (proxyBounds is not { IsValid: 1 } bounds) continue;

            if (selectedBounds.Any(sb => BoundsIntersect2D(sb, bounds)))
                result.Add(proxy);
        }

        return result;
    }

    private static FBox? GetLandscapeProxyBounds2D(ALandscapeProxy proxy)
    {
        var componentSizeQuads = proxy.GetOrDefault<int>("ComponentSizeQuads");
        if (componentSizeQuads <= 0)
            componentSizeQuads = 63;

        var components = proxy.GetOrDefault("LandscapeComponents", Array.Empty<UObject>());
        if (components.Length == 0) return null;

        var minX = float.MaxValue;
        var minY = float.MaxValue;
        var maxX = float.MinValue;
        var maxY = float.MinValue;
        var foundAny = false;

        foreach (var componentObj in components)
        {
            if (componentObj is not USceneComponent sceneComponent) continue;

            var transform = sceneComponent.GetAbsoluteTransform();
            var x0 = transform.Translation.X;
            var y0 = transform.Translation.Y;
            var x1 = x0 + componentSizeQuads * transform.Scale3D.X;
            var y1 = y0 + componentSizeQuads * transform.Scale3D.Y;

            minX = Math.Min(minX, Math.Min(x0, x1));
            minY = Math.Min(minY, Math.Min(y0, y1));
            maxX = Math.Max(maxX, Math.Max(x0, x1));
            maxY = Math.Max(maxY, Math.Max(y0, y1));
            foundAny = true;
        }

        if (!foundAny) return null;

        return new FBox(new FVector(minX, minY, 0), new FVector(maxX, maxY, 0))
        {
            IsValid = 1,
        };
    }
}
