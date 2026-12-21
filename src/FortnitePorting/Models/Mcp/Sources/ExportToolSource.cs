using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CUE4Parse.UE4.Assets.Exports;
using FortnitePorting.Exporting.Models;
using FortnitePorting.Models.Assets.Asset;
using FortnitePorting.Services;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace FortnitePorting.Models.Mcp.Sources;

public class ExportToolSource(
    CUE4ParseService ueParse,
    AssetLoaderService assetLoader,
    ExportService exporter,
    SettingsService settings) : McpToolSourceBase
{
    private readonly ConcurrentDictionary<string, TrackedExport> _exports = new();

    public override IEnumerable<McpServerTool> GetTools()
    {
        yield return McpServerTool.Create(
            ExportAssetAsync,
            new McpServerToolCreateOptions
            {
                Name = "export_asset",
                Description = "Export one or more loaded assets."
            }
        );

        yield return McpServerTool.Create(
            ExportFileAsync,
            new McpServerToolCreateOptions
            {
                Name = "export_file",
                Description = "Export one or more packages by path."
            }
        );

        yield return McpServerTool.Create(
            GetExportSettings,
            new McpServerToolCreateOptions
            {
                Name = "get_export_settings",
                Description = "Get export settings for a location."
            }
        );

        yield return McpServerTool.Create(
            SetExportSettings,
            new McpServerToolCreateOptions
            {
                Name = "set_export_settings",
                Description = "Update an export setting by key and value."
            }
        );

        yield return McpServerTool.Create(
            GetExportStatus,
            new McpServerToolCreateOptions
            {
                Name = "get_export_status",
                Description = "Get status of tracked exports."
            }
        );

        yield return McpServerTool.Create(
            CancelExport,
            new McpServerToolCreateOptions
            {
                Name = "cancel_export",
                Description = "Cancel an active export by id."
            }
        );
    }

    public record AssetExportRequest(EExportType Type, string Id, Dictionary<string, string[]>? Styles = null);

    private async Task<CallToolResult> ExportAssetAsync(
        AssetExportRequest[] assets,
        EExportLocation location = EExportLocation.AssetsFolder,
        string? customPath = null)
    {
        if (assets is not { Length: > 0 })
            return ErrorResult("At least one asset is required.");

        var assetInfos = new List<AssetInfo>(assets.Length);
        foreach (var request in assets)
        {
            if (!assetLoader.TryGet(request.Type, out var loader))
                return ErrorResult($"Asset type '{request.Type}' does not have an implemented loader.");

            if (!loader!.FinishedLoading)
                return ErrorResult($"Asset category '{loader.Type}' is not loaded yet. Call load_asset_category first.");

            var item = loader.Source.Items
                .OfType<AssetItem>()
                .FirstOrDefault(x => x.CreationData.ID.Equals(request.Id, StringComparison.OrdinalIgnoreCase));

            if (item is null)
                return ErrorResult($"Asset '{request.Id}' not found in '{loader.Type}'.");

            var assetInfo = loader.StyleDictionary.TryGetValue(item.CreationData.DisplayName, out var stylePaths)
                ? new AssetInfo(item, stylePaths)
                : new AssetInfo(item);

            if (request.Styles is { Count: > 0 })
            {
                foreach (var (channelName, styleNames) in request.Styles)
                {
                    var channel = assetInfo.StyleInfos
                        .FirstOrDefault(c => c.ChannelName.Equals(channelName, StringComparison.OrdinalIgnoreCase));
                    if (channel is null || styleNames is not { Length: > 0 })
                        continue;

                    var matching = channel.StyleDatas
                        .Where(s => styleNames.Contains(s.StyleName, StringComparer.OrdinalIgnoreCase))
                        .ToList();

                    if (matching.Count == 0)
                        continue;

                    if (channel.MultiSelect)
                    {
                        channel.SelectedItems.Clear();
                        foreach (var style in matching)
                            channel.SelectedItems.Add(style);
                    }
                    else
                    {
                        channel.SelectedStyleIndex = channel.StyleDatas.IndexOf(matching[0]);
                    }
                }
            }

            assetInfos.Add(assetInfo);
        }

        var target = assetInfos.Count == 1
            ? assetInfos[0].Asset.CreationData.ID
            : $"{assetInfos.Count} assets";
        var type = assetInfos.Count == 1
            ? assetInfos[0].Asset.CreationData.ExportType.ToString()
            : "Batch";

        var metaData = settings.ExportSettings.CreateExportMeta(location, customPath);
        var tracked = TrackExport(target, type, location, metaData);

        try
        {
            var success = await exporter.Export(assetInfos, metaData);
            var canceled = tracked.MetaData.CancellationToken.IsCancellationRequested;
            tracked.Finish(success, canceled);

            return JsonResult(new
            {
                exportId = tracked.Id,
                success,
                canceled,
                count = assetInfos.Count,
                assets = assetInfos.Select(x => new
                {
                    id = x.Asset.CreationData.ID,
                    displayName = x.Asset.CreationData.DisplayName,
                    type = x.Asset.CreationData.ExportType.ToString()
                }),
                location = location.ToString(),
                assetsRoot = metaData.AssetsRoot,
                exportedFiles = metaData.ExportedFiles.Keys.OrderBy(x => x)
            });
        }
        catch (Exception e)
        {
            tracked.Fail(e.Message);
            return ErrorResult($"Export '{tracked.Id}' failed: {e.Message}");
        }
    }

    private async Task<CallToolResult> ExportFileAsync(
        string[] paths,
        EExportLocation location = EExportLocation.AssetsFolder,
        string? customPath = null)
    {
        if (ueParse.Provider is null)
            return ErrorResult("CUE4Parse provider is not initialized yet. Check status and try again.");

        if (paths is not { Length: > 0 })
            return ErrorResult("At least one package path is required.");

        var loadedObjects = new List<(string FixedPath, UObject Asset)>(paths.Length);
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path))
                return ErrorResult("Package path cannot be empty.");

            var fixedPath = exporter.FixPath(path);
            var asset = await ueParse.Provider.SafeLoadPackageObjectAsync(fixedPath);
            if (asset is null)
                return ErrorResult($"Failed to load asset at '{path}'.");

            if (exporter.DetermineExportType(asset) is EExportType.None)
                return ErrorResult($"Could not determine export type for '{path}' (loaded type: {asset.ExportType}).");

            loadedObjects.Add((fixedPath, asset));
        }

        var target = loadedObjects.Count == 1
            ? loadedObjects[0].FixedPath
            : $"{loadedObjects.Count} files";

        var metaData = settings.ExportSettings.CreateExportMeta(location, customPath);
        var tracked = TrackExport(target, "File", location, metaData);

        try
        {
            var success = await exporter.Export(loadedObjects.Select(x => x.Asset), metaData);
            var canceled = tracked.MetaData.CancellationToken.IsCancellationRequested;
            tracked.Finish(success, canceled);

            return JsonResult(new
            {
                exportId = tracked.Id,
                success,
                canceled,
                count = loadedObjects.Count,
                files = loadedObjects.Select(x => new
                {
                    path = x.FixedPath,
                    name = x.Asset.Name
                }),
                location = location.ToString(),
                assetsRoot = metaData.AssetsRoot,
                exportedFiles = metaData.ExportedFiles.Keys.OrderBy(x => x)
            });
        }
        catch (Exception e)
        {
            tracked.Fail(e.Message);
            return ErrorResult($"Export '{tracked.Id}' failed: {e.Message}");
        }
    }

    private CallToolResult GetExportSettings(EExportLocation location = EExportLocation.AssetsFolder)
    {
        var vm = settings.ExportSettings.GetSettingsViewModel(location);
        return JsonResult(new
        {
            location = location.ToString(),
            assetsRoot = settings.Application.AssetPath,
            settings = vm.ToExportSettings()
        });
    }

    private CallToolResult SetExportSettings(
        string key,
        string value,
        EExportLocation location = EExportLocation.AssetsFolder)
    {
        if (string.IsNullOrWhiteSpace(key))
            return ErrorResult("key is required.");

        var vm = settings.ExportSettings.GetSettingsViewModel(location);
        var prop = vm.GetType().GetProperty(key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (prop is null || !prop.CanWrite)
            return ErrorResult($"Setting '{key}' not found or is read-only.");

        try
        {
            var targetType = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            var converted = targetType.IsEnum
                ? Enum.Parse(targetType, value, ignoreCase: true)
                : Convert.ChangeType(value, targetType);

            prop.SetValue(vm, converted);
            settings.Save();
        }
        catch (Exception e)
        {
            return ErrorResult($"Failed to set '{prop.Name}' to '{value}': {e.Message}");
        }

        return JsonResult(new
        {
            location = location.ToString(),
            key = prop.Name,
            value = prop.GetValue(vm)
        });
    }

    private CallToolResult GetExportStatus(string? id = null)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            if (!_exports.TryGetValue(id, out var entry))
                return ErrorResult($"Export '{id}' not found.");

            return JsonResult(entry.ToDto());
        }

        return JsonResult(_exports.Values.OrderByDescending(x => x.StartedAt).Select(x => x.ToDto()));
    }

    private CallToolResult CancelExport(string id)
    {
        if (!_exports.TryGetValue(id, out var entry))
            return ErrorResult($"Export '{id}' not found.");

        if (entry.Status != "running")
            return ErrorResult($"Export '{id}' is already {entry.Status}.");

        entry.MetaData.Cancel();
        return JsonResult(new
        {
            id = entry.Id,
            canceled = true
        });
    }

    private TrackedExport TrackExport(string target, string type, EExportLocation location, ExportDataMeta metaData)
    {
        var tracked = new TrackedExport(target, type, location, metaData);
        metaData.UpdateProgress += (name, current, total) =>
        {
            tracked.CurrentName = name;
            tracked.Current = current;
            tracked.Total = total;
        };

        _exports[tracked.Id] = tracked;
        return tracked;
    }

    private sealed class TrackedExport(string target, string type, EExportLocation location, ExportDataMeta metaData)
    {
        public string Id { get; } = Guid.NewGuid().ToString("N")[..8];
        public string Target { get; } = target;
        public string Type { get; } = type;
        public string Location { get; } = location.ToString();
        public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;
        public ExportDataMeta MetaData { get; } = metaData;
        public string Status { get; private set; } = "running";
        public string? CurrentName { get; set; }
        public int Current { get; set; }
        public int Total { get; set; }
        public string? Error { get; private set; }

        public void Finish(bool success, bool canceled)
        {
            Status = canceled ? "canceled" : success ? "completed" : "failed";
        }

        public void Fail(string error)
        {
            Status = "failed";
            Error = error;
        }

        public object ToDto() => new
        {
            id = Id,
            target = Target,
            type = Type,
            location = Location,
            status = Status,
            currentName = CurrentName,
            current = Current,
            total = Total,
            startedAt = StartedAt,
            error = Error
        };
    }
}
