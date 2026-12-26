using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Engine;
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

    private async Task LoadMetadataAsync()
    {
        try
        {
            UObject? mapUIData = null;
            var entries = await GetRegistryEntriesAsync();
            if (entries.TryGetValue(WorldName, out var entry))
            {
                mapUIData = await UEParse.Provider.SafeLoadPackageObjectAsync(entry.MapUIDataPath);
                if (mapUIData is not null)
                    _projection = await LoadProjectionFromUIDataAsync(mapUIData, entry.MapManagerPath);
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
            pois.Add(new MapPOI(tag, text, uv));
        }

        return pois;
    }

    private static async Task<Dictionary<string, MapUIRegistryEntry>> GetRegistryEntriesAsync()
    {
        if (_registryEntries is not null) return _registryEntries;

        var entries = new Dictionary<string, MapUIRegistryEntry>(StringComparer.OrdinalIgnoreCase);
        var registry = await UEParse.Provider.SafeLoadPackageObjectAsync(MAP_UI_REGISTRY_PATH);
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

        return new MapProjection(worldOffset.X, worldOffset.Y, orthoWidth, rotate90);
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
            return new MapProjection(location.X, location.Y, orthoWidth, rotate90);
        }

        return null;
    }

    private sealed record MapUIRegistryEntry(string MapUIDataPath, string? MapManagerPath);
}
