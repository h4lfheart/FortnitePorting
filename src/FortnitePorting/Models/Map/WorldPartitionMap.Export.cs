using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Actor;
using CUE4Parse.UE4.Assets.Exports.Component;
using CUE4Parse.UE4.Assets.Exports.Component.Landscape;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.Core.Math;
using CUE4Parse.UE4.Objects.Engine;
using CUE4Parse.UE4.Objects.UObject;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace FortnitePorting.Models.Map;

public partial class WorldPartitionMap
{
    private static readonly Color HeightBaseColor = Color.FromRgb(0x79, 0x79, 0x79);
    private static readonly Color NormalBaseColor = Color.FromRgb(0x7f, 0x7f, 0xFF);

    [RelayCommand]
    public async Task SetTextureExportType(EMapTextureExportType type)
    {
        TextureExportType = type;
    }

    [RelayCommand]
    public async Task ExportImage()
    {
        if (TextureExportType is EMapTextureExportType.Minimap)
        {
            MapBitmap.Save(GetExportPath($"Minimap_{WorldName}"));
            MaskBitmap.Save(GetExportPath($"Minimap_Mask_{WorldName}"));
            App.Launch(ExportPath);
        }
        else
        {
            await ExportLandscapeMapsAsync(TextureExportType);
        }
    }

    [RelayCommand]
    public async Task Export()
    {
        _exportMeta = AppSettings.ExportSettings.CreateExportMeta(MapVM.ExportLocation);
        IsExporting = true;

        try
        {
            _exportMeta.WorldFlags = 0;
            if (WorldFlagsActors) _exportMeta.WorldFlags |= EWorldFlags.Actors;
            if (WorldFlagsInstancedFoliage) _exportMeta.WorldFlags |= EWorldFlags.InstancedFoliage;
            if (WorldFlagsLandscape) _exportMeta.WorldFlags |= EWorldFlags.Landscape;
            if (WorldFlagsHLODs) _exportMeta.WorldFlags |= EWorldFlags.HLODs;

            SelectedMaps.ForEach(map => map.Status = EWorldPartitionGridMapStatus.Waiting);

            var mapsToExport = SelectedMaps.ToList();
            var selectedBounds = Grids
                .Where(g => g.IsSelected)
                .Select(g => g.CellBounds)
                .ToList();

            if (WorldFlagsLandscape && _allStreamingCells.Count > 0 && selectedBounds.Count > 0)
            {
                var existingPaths = new HashSet<string>(mapsToExport.Select(m => m.Path), StringComparer.OrdinalIgnoreCase);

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

            var exportedProperly = true;
            foreach (var map in mapsToExport)
            {
                map.Status = EWorldPartitionGridMapStatus.Exporting;

                var world = await UEParse.Provider.SafeLoadPackageObjectAsync<UWorld>(map.Path);
                if (world is null) continue;

                exportedProperly &= await Exporter.Export(world, EExportType.World, _exportMeta);

                if (_exportMeta.CancellationToken.IsCancellationRequested)
                {
                    exportedProperly = false;
                    break;
                }

                map.Status = EWorldPartitionGridMapStatus.Finished;
            }

            if (exportedProperly && WorldFlagsLandscape && !IncludeMainLevel && _level is not null && selectedBounds.Count > 0)
            {
                var matchingProxies = await GetIntersectingLandscapeProxiesAsync(_level, selectedBounds);
                foreach (var proxy in matchingProxies)
                {
                    exportedProperly &= await Exporter.Export(proxy, EExportType.World, _exportMeta);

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

    private async Task ExportLandscapeMapsAsync(EMapTextureExportType exportType)
    {
        if (_level is null) return;

        var heightTileInfos = new List<MapTextureTileInfo>();
        var weightmapTileInfos = new Dictionary<string, List<MapTextureTileInfo>>();

        async Task<int> CollectTileInfos(ULevel level)
        {
            var proxyDetectedCount = 0;
            foreach (var actorLazy in level.Actors)
            {
                if (actorLazy.IsNull) continue;

                var actor = await actorLazy.LoadAsync();
                if (actor is null) continue;

                if (actor is not ALandscapeProxy && !actor.ExportType.Equals("Landscape", StringComparison.OrdinalIgnoreCase)) continue;

                proxyDetectedCount++;

                var landscapeComponents = actor.GetOrDefault("LandscapeComponents", Array.Empty<UObject>());
                foreach (var landscapeComponent in landscapeComponents)
                {
                    var x = landscapeComponent.GetOrDefault<int>("SectionBaseX");
                    var y = landscapeComponent.GetOrDefault<int>("SectionBaseY");

                    switch (exportType)
                    {
                        case EMapTextureExportType.Height or EMapTextureExportType.Normal
                            when landscapeComponent.TryGetValue(out UTexture2D heightTexture, "HeightmapTexture"):
                        {
                            heightTileInfos.Add(new MapTextureTileInfo(heightTexture.DecodeImageSharp()!, x, y));
                            break;
                        }
                        case EMapTextureExportType.Weight
                            when landscapeComponent.TryGetValue(out UTexture2D[] weightmapTextures, "WeightmapTextures")
                                 && landscapeComponent.TryGetValue(out FWeightmapLayerAllocationInfo[] weightmapAllocations, "WeightmapLayerAllocations"):
                        {
                            var weightmapImages = weightmapTextures.Select(tex => tex.DecodeImageSharp()).ToList();
                            foreach (var weightmapLayerInfo in weightmapAllocations)
                            {
                                var layerInfo = await weightmapLayerInfo.LayerInfo.LoadAsync();
                                var layerName = layerInfo.Get<FName>("LayerName").Text;
                                weightmapTileInfos.TryAdd(layerName, []);
                                weightmapTileInfos[layerName].Add(new MapTextureTileInfo(weightmapImages[weightmapLayerInfo.WeightmapTextureIndex]!, x, y, weightmapLayerInfo.WeightmapTextureChannel));
                            }

                            break;
                        }
                    }
                }
            }

            return proxyDetectedCount;
        }

        var proxyCount = await CollectTileInfos(_level);

        if (proxyCount == 0)
        {
            var worldSettings = _level.Get<UObject>("WorldSettings");
            var worldPartition = worldSettings.Get<UObject>("WorldPartition");
            var runtimeHash = worldPartition.Get<UObject>("RuntimeHash");
            foreach (var streamingGrid in runtimeHash.GetOrDefault("StreamingGrids", Array.Empty<FStructFallback>()))
            {
                foreach (var gridLevel in streamingGrid.GetOrDefault("GridLevels", Array.Empty<FStructFallback>()))
                foreach (var layerCell in gridLevel.GetOrDefault("LayerCells", Array.Empty<FStructFallback>()))
                foreach (var gridCell in layerCell.GetOrDefault("GridCells", Array.Empty<UObject>()))
                {
                    var levelStreaming = gridCell.GetOrDefault<UObject?>("LevelStreaming");
                    if (levelStreaming is null) continue;

                    var worldAsset = levelStreaming.Get<FSoftObjectPath>("WorldAsset");
                    var world = await worldAsset.LoadAsync<UWorld>();
                    var level = await world.PersistentLevel.LoadAsync<ULevel>();
                    proxyCount += await CollectTileInfos(level);
                }

                break;
            }
        }

        switch (exportType)
        {
            case EMapTextureExportType.Height:
            {
                async Task ExportHeightMap(string folderName = "")
                {
                    var heightImage = new Image<L16>(2048, 2048);
                    heightImage.Mutate(ctx => ctx.Fill(MapInfo.Name.Equals("Rufus") ? Color.Black : HeightBaseColor));

                    var minX = Math.Abs(heightTileInfos.Min(x => x.X));
                    var minY = Math.Abs(heightTileInfos.Min(x => x.Y));

                    var normalizedTiles = heightTileInfos.Select(info => info with { X = info.X + minX, Y = info.Y + minY });
                    foreach (var heightTileInfo in normalizedTiles)
                    {
                        if (heightTileInfo.Image.Width > 128 || heightTileInfo.Image.Height > 128) continue;
                        PixelOperations(heightTileInfo, (color, x, y, _) =>
                        {
                            if (x >= 2048 || y >= 2048) return;

                            var correctedColor = (ushort)((color.R << 8) | color.G);
                            heightImage[x, y] = new L16(correctedColor);
                        });
                    }

                    await heightImage.SaveAsPngAsync(GetExportPath($"Height_{WorldName}", folderName));
                }

                if (MapInfo.Name.Equals("Rufus"))
                {
                    await ExportHeightMap("BaseMap");
                    await ExportHeightMap("SnowBiome");
                }
                else
                {
                    await ExportHeightMap();
                }
                break;
            }
            case EMapTextureExportType.Normal:
            {
                async Task ExportNormalMap(string folderName = "", Predicate<MapTextureTileInfo>? predicate = null)
                {
                    var normalImage = new Image<Rgb24>(2048, 2048);
                    normalImage.Mutate(ctx => ctx.Fill(NormalBaseColor));

                    var minX = Math.Abs(heightTileInfos.Min(x => x.X));
                    var minY = Math.Abs(heightTileInfos.Min(x => x.Y));

                    var normalizedTiles = heightTileInfos.Select(info => info with { X = info.X + minX, Y = info.Y + minY });
                    foreach (var heightTileInfo in normalizedTiles)
                    {
                        if (predicate is not null && !predicate(heightTileInfo)) continue;
                        PixelOperations(heightTileInfo, (color, x, y, _) =>
                        {
                            if (x >= 2048 || y >= 2048) return;

                            normalImage[x, y] = new Rgb24(color.B, color.A, 0xFF);
                        });
                    }

                    await normalImage.SaveAsPngAsync(GetExportPath($"Normal_{WorldName}", folderName));
                }

                if (MapInfo.Name.Equals("Rufus"))
                {
                    await ExportNormalMap("BaseMap", info => info.Image.Width <= 128 || info.Image.Height <= 128);
                    await ExportNormalMap("SnowBiome", info => info.Image.Width > 128 || info.Image.Height > 128);
                }
                else
                {
                    await ExportNormalMap(predicate: info => info.Image is { Width: <= 128, Height: <= 128 });
                }

                break;
            }
            case EMapTextureExportType.Weight:
            {
                async Task ExportWeightMap(string layerName, List<MapTextureTileInfo> weightTileInfos, string folderName = "", Predicate<MapTextureTileInfo>? predicate = null)
                {
                    var weightImage = new Image<L8>(2048, 2048);

                    var minX = Math.Abs(weightTileInfos.Min(x => x.X));
                    var minY = Math.Abs(weightTileInfos.Min(x => x.Y));

                    var normalizedTiles = weightTileInfos.Select(info => info with { X = info.X + minX, Y = info.Y + minY });
                    foreach (var weightTileInfo in normalizedTiles)
                    {
                        if (predicate is not null && !predicate(weightTileInfo)) continue;
                        PixelOperations(weightTileInfo, (color, x, y, channel) =>
                        {
                            if (x >= 2048 || y >= 2048) return;

                            var l8 = channel switch
                            {
                                0 => color.R,
                                1 => color.G,
                                2 => color.B,
                                3 => color.A,
                                _ => (byte)0,
                            };

                            weightImage[x, y] = new L8(l8);
                        });
                    }

                    await weightImage.SaveAsPngAsync(GetExportPath($"Weight_{layerName}_{WorldName}", folderName));
                }

                foreach (var (layerName, weightTileInfos) in weightmapTileInfos)
                {
                    if (MapInfo.Name.Equals("Rufus"))
                    {
                        await ExportWeightMap(layerName, weightTileInfos, "BaseMap", info => info.Image.Width <= 128 || info.Image.Height <= 128);
                        await ExportWeightMap(layerName, weightTileInfos, "SnowBiome", info => info.Image.Width > 128 || info.Image.Height > 128);
                    }
                    else
                    {
                        await ExportWeightMap(layerName, weightTileInfos, predicate: info => info.Image is { Width: <= 128, Height: <= 128 });
                    }
                }
                break;
            }
        }

        App.Launch(ExportPath);
    }

    private string GetExportPath(string name, string folderName = "")
    {
        if (!string.IsNullOrEmpty(folderName))
        {
            var folderPath = Path.Combine(ExportPath, folderName);
            Directory.CreateDirectory(folderPath);
            return Path.Combine(folderPath, name + ".png");
        }

        return Path.Combine(ExportPath, name + ".png");
    }

    private static void PixelOperations(MapTextureTileInfo tileInfo, Action<Rgba32, int, int, int> action)
    {
        for (var texX = 0; texX < tileInfo.Image.Width; texX++)
        {
            for (var texY = 0; texY < tileInfo.Image.Height; texY++)
            {
                var color = tileInfo.Image[texX, texY];
                var xOffset = texX + tileInfo.X;
                var yOffset = texY + tileInfo.Y;

                action(color, xOffset, yOffset, tileInfo.ChannelIndex);
            }
        }
    }
}

public record MapTextureTileInfo(Image<Rgba32> Image, int X, int Y, int ChannelIndex = -1);

public enum EMapTextureExportType
{
    [Description("Minimap")]
    Minimap,

    [Description("Heightmap")]
    Height,

    [Description("Normalmap")]
    Normal,

    [Description("Weightmaps")]
    Weight
}
