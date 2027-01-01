using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Avalonia;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Assets.Exports.Material;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.Core.i18N;
using CUE4Parse.UE4.Objects.Core.Math;
using CUE4Parse.UE4.Objects.Engine;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse.Utils;
using Log = Serilog.Log;

namespace FortnitePorting.Models.Map;

public partial class WorldPartitionMap
{
    private const string MAP_UI_REGISTRY_PATH = "FortniteGame/Content/UI/IngameMap/MapUIPluginRegistry";

    private static Dictionary<string, MapUIRegistryEntry>? _registryEntries;
    private static bool _hasMapUIRegistry;

    private EMapCategory ResolveCategory(UObject? mapUIData)
    {
        if (MapInfo.IsNonDisplay) return EMapCategory.Other;
        if (mapUIData?.GetOrDefault<bool>("bUEFNMap") == true) return EMapCategory.ReloadBlitz;
        if (!MapInfo.IsPublished) return EMapCategory.Other;

        return EMapCategory.BattleRoyale;
    }

    private async Task<UObject?> LoadMapUIDataAsync()
    {
        try
        {
            var entries = await GetRegistryEntriesAsync();
            if (!entries.TryGetValue(WorldName, out var entry)) return null;

            return await UEParse.Provider.SafeLoadPackageObjectAsync(entry.MapUIDataPath);
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to load map UI data for {WorldName}", WorldName);
            return null;
        }
    }

    private async Task LoadMetadataAsync(UObject? mapUIData)
    {
        try
        {
            if (mapUIData is not null)
            {
                var entries = await GetRegistryEntriesAsync();
                var mapManagerPath = entries.TryGetValue(WorldName, out var entry) ? entry.MapManagerPath : null;
                _projection = await LoadProjectionFromUIDataAsync(mapUIData, mapManagerPath);
            }

            _projection ??= await LoadProjectionFromCameraAsync();

            if (mapUIData is not null && _projection is not null)
                POIs = await LoadPOIsAsync(mapUIData, _projection);
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to load map metadata for {WorldName}", WorldName);
        }
    }

    private static async Task<UTexture2D?> LoadMinimapTextureAsync(UObject mapUIData)
    {
        var materialPath = mapUIData.GetOrDefault<FSoftObjectPath>("MapMaterial").AssetPathName.Text;
        if (string.IsNullOrWhiteSpace(materialPath)) return null;

        var material = await UEParse.Provider.SafeLoadPackageObjectAsync(materialPath.SubstringBeforeLast("."));
        if (material is UMaterialInstanceConstant materialInstance)
        {
            var mapTextureParam = materialInstance.TextureParameterValues
                .FirstOrDefault(p => p.ParameterInfo.Name.Text?.Equals("MapTexture", StringComparison.OrdinalIgnoreCase) ?? false);
            return mapTextureParam?.ParameterValue.Load<UTexture2D>();
        }

        if (material is UMaterial baseMaterial)
        {
            var referencedTextures = baseMaterial.GetOrDefault("ReferencedDefaultTextures", Array.Empty<FPackageIndex>());
            if (referencedTextures.Length == 0)
                referencedTextures = baseMaterial.GetOrDefault("ReferencedTextures", Array.Empty<FPackageIndex>());

            foreach (var textureLazy in referencedTextures)
            {
                if (textureLazy is null || textureLazy.IsNull) continue;

                var texture = await textureLazy.LoadAsync<UTexture2D>();
                if (texture is null) continue;
                if (texture.Name.Contains("Mask", StringComparison.OrdinalIgnoreCase)
                    || texture.Name.Contains("Noise", StringComparison.OrdinalIgnoreCase))
                    continue;

                return texture;
            }
        }

        return null;
    }

    private async Task AssignPOIRegionsAsync(UObject mapUIData)
    {
        if (_projection is null || POIs.Count == 0 || Grids.Count == 0) return;

        try
        {
            if (await AssignPOIRegionsByDiscoveryBitsAsync(mapUIData))
                return;

            AssignPOIRegionsByFloodFill();
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to assign POI regions for {WorldName}", WorldName);
        }
    }

    private async Task<bool> AssignPOIRegionsByDiscoveryBitsAsync(UObject mapUIData)
    {
        var discoveryBitToTag = await LoadDiscoveryBitsAsync(mapUIData);
        if (discoveryBitToTag.Count == 0) return false;

        var discoverabilityTexture = await LoadDiscoverabilityTextureAsync(mapUIData);
        using var image = discoverabilityTexture?.DecodeImageSharp();
        if (image is null || image.Width <= 0 || image.Height <= 0) return false;

        const int samples = 5;
        var mappedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var grid in Grids)
        {
            var bounds = grid.CellBounds;
            var a = _projection!.WorldToRawUV(bounds.Min.X, bounds.Min.Y);
            var b = _projection.WorldToRawUV(bounds.Max.X, bounds.Max.Y);
            var minU = Math.Min(a.X, b.X);
            var maxU = Math.Max(a.X, b.X);
            var minV = Math.Min(a.Y, b.Y);
            var maxV = Math.Max(a.Y, b.Y);

            for (var sy = 0; sy < samples; sy++)
            {
                var tv = (sy + 0.5) / samples;
                var py = (int) Math.Clamp((minV + (maxV - minV) * tv) * image.Height, 0, image.Height - 1);
                for (var sx = 0; sx < samples; sx++)
                {
                    var tu = (sx + 0.5) / samples;
                    var px = (int) Math.Clamp((minU + (maxU - minU) * tu) * image.Width, 0, image.Width - 1);

                    var bitId = image[px, py].R;
                    if (!discoveryBitToTag.TryGetValue(bitId, out var tag)) continue;

                    grid.POITags.Add(tag);
                    mappedTags.Add(tag);
                }
            }
        }

        foreach (var poi in POIs)
            poi.HasRegion = mappedTags.Contains(poi.Tag);

        return true;
    }

    private void AssignPOIRegionsByFloodFill()
    {
        if (_projection is null || POIs.Count == 0 || Grids.Count == 0) return;

        var centers = new Dictionary<WorldPartitionGrid, Vector2>(Grids.Count);
        var minU = double.MaxValue;
        var minV = double.MaxValue;
        var cellWidth = double.MaxValue;
        var cellHeight = double.MaxValue;

        foreach (var grid in Grids)
        {
            var uvRect = _projection.WorldBoundsToUVRect(grid.CellBounds);
            centers[grid] = new Vector2(
                (float) (uvRect.MinU + uvRect.WidthU * 0.5),
                (float) (uvRect.MinV + uvRect.HeightV * 0.5));
            minU = Math.Min(minU, uvRect.MinU);
            minV = Math.Min(minV, uvRect.MinV);
            cellWidth = Math.Min(cellWidth, uvRect.WidthU);
            cellHeight = Math.Min(cellHeight, uvRect.HeightV);
        }

        if (cellWidth <= 0 || cellHeight <= 0 || double.IsInfinity(cellWidth) || double.IsInfinity(cellHeight))
            return;

        var coords = new Dictionary<WorldPartitionGrid, PixelPoint>(Grids.Count);
        var lookup = new Dictionary<PixelPoint, WorldPartitionGrid>(Grids.Count);
        foreach (var grid in Grids)
        {
            var uvRect = _projection.WorldBoundsToUVRect(grid.CellBounds);
            var coord = new PixelPoint(
                (int) Math.Round((uvRect.MinU - minU) / cellWidth),
                (int) Math.Round((uvRect.MinV - minV) / cellHeight));
            coords[grid] = coord;
            lookup[coord] = grid;
        }

        var owners = new Dictionary<PixelPoint, MapPOI>();
        var queue = new Queue<PixelPoint>();
        var mappedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var poi in POIs)
        {
            WorldPartitionGrid? seed = null;
            var bestDistSq = float.MaxValue;
            foreach (var grid in Grids)
            {
                var distSq = Vector2.DistanceSquared(centers[grid], poi.UV);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    seed = grid;
                }
            }

            if (seed is null) continue;

            var seedCoord = coords[seed];
            seed.POITags.Add(poi.Tag);
            mappedTags.Add(poi.Tag);

            if (owners.TryAdd(seedCoord, poi))
                queue.Enqueue(seedCoord);
        }

        PixelPoint[] neighbors =
        [
            new(-1, 0),
            new(1, 0),
            new(0, -1),
            new(0, 1)
        ];

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            var owner = owners[current];

            foreach (var offset in neighbors)
            {
                var next = new PixelPoint(current.X + offset.X, current.Y + offset.Y);
                if (owners.ContainsKey(next)) continue;
                if (!lookup.TryGetValue(next, out var neighborGrid)) continue;

                owners[next] = owner;
                neighborGrid.POITags.Add(owner.Tag);
                mappedTags.Add(owner.Tag);
                queue.Enqueue(next);
            }
        }

        foreach (var poi in POIs)
            poi.HasRegion = mappedTags.Contains(poi.Tag);
    }

    private static async Task<Dictionary<int, string>> LoadDiscoveryBitsAsync(UObject mapUIData)
    {
        var regionsDataPath = mapUIData.GetOrDefault<FSoftObjectPath>("RegionsData").AssetPathName.Text;
        if (string.IsNullOrWhiteSpace(regionsDataPath)) return [];

        var regionsTable = await UEParse.Provider.SafeLoadPackageObjectAsync<UDataTable>(regionsDataPath.SubstringBeforeLast("."));
        if (regionsTable is null) return [];

        var discoveryBitToTag = new Dictionary<int, string>();
        foreach (var (_, rowData) in regionsTable.RowMap)
        {
            var regionTag = rowData.GetOrDefault<FStructFallback?>("MapRegionTag")
                ?.GetOrDefault<FName>("TagName").Text;
            if (string.IsNullOrWhiteSpace(regionTag)) continue;

            var discoveryBitId = rowData.GetOrDefault<int>("DiscoveryBitId");
            if (discoveryBitId < 0) continue;

            discoveryBitToTag[discoveryBitId] = regionTag;
        }

        return discoveryBitToTag;
    }

    private static async Task<UTexture2D?> LoadDiscoverabilityTextureAsync(UObject mapUIData)
    {
        var stencilMaterialPath = mapUIData.GetOrDefault<FSoftObjectPath>("MapMaskStencilMaterial").AssetPathName.Text;
        if (string.IsNullOrWhiteSpace(stencilMaterialPath)) return null;

        var stencilMaterial = await UEParse.Provider.SafeLoadPackageObjectAsync<UMaterialInstanceConstant>(stencilMaterialPath.SubstringBeforeLast("."));
        if (stencilMaterial is null) return null;

        var discoverabilityParam = stencilMaterial.TextureParameterValues
            .FirstOrDefault(p => p.ParameterInfo.Name.Text?.Equals("Map Discoverability", StringComparison.OrdinalIgnoreCase) ?? false);
        return discoverabilityParam?.ParameterValue.Load<UTexture2D>();
    }

    private static async Task<IReadOnlyList<MapPOI>> LoadPOIsAsync(UObject mapUIData, MapProjection projection)
    {
        var markersPath = mapUIData.GetOrDefault<FSoftObjectPath>("FrontEndMapMarkers").AssetPathName.Text;
        if (string.IsNullOrWhiteSpace(markersPath)) return [];

        var markersTable = await UEParse.Provider.SafeLoadPackageObjectAsync<UDataTable>(markersPath.SubstringBeforeLast("."));
        if (markersTable is null) return [];

        var pois = new List<MapPOI>();
        foreach (var (rowName, rowData) in markersTable.RowMap)
        {
            var tag = rowName.Text ?? string.Empty;
            if (!tag.StartsWith("Athena.Location.POI.", StringComparison.OrdinalIgnoreCase)) continue;

            var text = rowData.GetOrDefault<FText?>("Text")?.Text;
            if (string.IsNullOrWhiteSpace(text)) continue;

            var worldLocation = rowData.GetOrDefault<FVector>("WorldLocation");
            var uv = projection.WorldToUV(worldLocation.X, worldLocation.Y);
            pois.Add(new MapPOI(tag, text.ToUpper(), uv));
        }

        return pois;
    }

    private static async Task<Dictionary<string, MapUIRegistryEntry>> GetRegistryEntriesAsync()
    {
        if (_registryEntries is not null) return _registryEntries;

        var entries = new Dictionary<string, MapUIRegistryEntry>(StringComparer.OrdinalIgnoreCase);
        var registry = await UEParse.Provider.SafeLoadPackageObjectAsync(MAP_UI_REGISTRY_PATH);
        _hasMapUIRegistry = registry is not null;
        if (registry is not null)
        {
            foreach (var entry in registry.GetOrDefault("Entries", Array.Empty<FStructFallback>()))
            {
                var mapName = entry.GetOrDefault<FName>("MapName").Text;
                var mapUIDataPath = entry.GetOrDefault<string>("MapUIPluginPath");
                if (string.IsNullOrWhiteSpace(mapName) || string.IsNullOrWhiteSpace(mapUIDataPath)) continue;

                var mapManagerPaths = entry.GetOrDefault("MapManagerPaths", Array.Empty<string>());
                var mapManagerPath = mapManagerPaths.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path));

                entries[mapName] = new MapUIRegistryEntry(mapUIDataPath.SubstringBeforeLast("."), mapManagerPath);
            }
        }

        _registryEntries = entries;
        return entries;
    }

    private static async Task<MapProjection?> LoadProjectionFromUIDataAsync(UObject mapUIData, string? mapManagerPath)
    {
        var cameraDataPath = mapUIData.GetOrDefault<FSoftObjectPath>("CaptureCameraFrontendData").AssetPathName.Text;
        if (string.IsNullOrWhiteSpace(cameraDataPath)) return null;

        var cameraData = await UEParse.Provider.SafeLoadPackageObjectAsync(cameraDataPath.SubstringBeforeLast("."));
        if (cameraData is null) return null;

        double orthoWidth = cameraData.TryGetValue(out int orthoWidthInt, "OrthoWidth")
            ? orthoWidthInt
            : cameraData.GetOrDefault<float>("OrthoWidth");
        if (orthoWidth <= 0) return null;

        var worldOffset = cameraData.GetOrDefault<FVector2D>("WorldOffset");
        var rotation = cameraData.GetOrDefault<float>("Rotation");
        var rotationOffset = await LoadMapManagerRotationOffsetAsync(mapManagerPath);
        var rotate90 = Math.Abs(Math.Abs(rotationOffset - rotation) - 90f) < 1f;
        var rotateRaw90 = Math.Abs(Math.Abs(rotation) - 90f) < 1f;

        return new MapProjection(worldOffset.X, worldOffset.Y, orthoWidth, rotate90, rotateRaw90);
    }

    private static async Task<float> LoadMapManagerRotationOffsetAsync(string? mapManagerPath)
    {
        if (string.IsNullOrWhiteSpace(mapManagerPath)) return 0f;

        var managerClass = await UEParse.Provider.SafeLoadPackageObjectAsync<UBlueprintGeneratedClass>(mapManagerPath.SubstringBeforeLast("."));
        if (managerClass?.ClassDefaultObject is null) return 0f;

        var obj = await managerClass.ClassDefaultObject.LoadAsync();
        return obj?.GetOrDefault<float>("RotationOffset") ?? 0f;
    }

    private async Task<MapProjection?> LoadProjectionFromCameraAsync()
    {
        if (_level is null) return null;

        foreach (var actorLazy in _level.Actors)
        {
            if (actorLazy is null || actorLazy.IsNull) continue;

            var actor = await actorLazy.LoadAsync();
            if (actor is null || !actor.ExportType.Equals("CameraActor", StringComparison.OrdinalIgnoreCase))
                continue;

            var tags = actor.GetOrDefault("Tags", Array.Empty<FName>());
            var isMinimapCamera = tags.Any(t => t.Text?.Equals("MinimapCaptureCamera", StringComparison.OrdinalIgnoreCase) ?? false);
            if (!isMinimapCamera) continue;

            var cameraComponent = await actor.GetOrDefault<FPackageIndex>("CameraComponent").LoadAsync();
            var rootComponent = await actor.GetOrDefault<FPackageIndex>("RootComponent").LoadAsync();
            if (cameraComponent is null || rootComponent is null) continue;

            var orthoWidth = cameraComponent.GetOrDefault<float>("OrthoWidth");
            if (orthoWidth <= 0) continue;

            var location = rootComponent.GetOrDefault<FVector>("RelativeLocation");
            var roll = cameraComponent.GetOrDefault<FRotator>("RelativeRotation").Roll;
            var rotate90 = Math.Abs(Math.Abs(roll) - 90f) < 1f;
            return new MapProjection(location.X, location.Y, orthoWidth, rotate90, rotate90);
        }

        return null;
    }

    private sealed record MapUIRegistryEntry(string MapUIDataPath, string? MapManagerPath);
}
