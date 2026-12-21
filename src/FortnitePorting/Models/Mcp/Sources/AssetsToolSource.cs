using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CUE4Parse_Conversion.Textures;
using CUE4Parse.UE4.Assets.Exports.Texture;
using FortnitePorting.Models.Assets.Asset;
using FortnitePorting.Services;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Newtonsoft.Json;
using SkiaSharp;

namespace FortnitePorting.Models.Mcp.Sources;

public class AssetsToolSource(
    CUE4ParseService ueParse,
    AssetLoaderService assetLoader) : McpToolSourceBase
{
    public override IEnumerable<McpServerTool> GetTools()
    {
        yield return McpServerTool.Create(
            ListAssetCategories,
            new McpServerToolCreateOptions
            {
                Name = "list_asset_categories",
                Description = "List asset categories and load state."
            }
        );

        yield return McpServerTool.Create(
            LoadAssetCategoryAsync,
            new McpServerToolCreateOptions
            {
                Name = "load_asset_category",
                Description = "Load an asset category by EExportType."
            }
        );

        yield return McpServerTool.Create(
            PauseAssetCategory,
            new McpServerToolCreateOptions
            {
                Name = "pause_asset_category",
                Description = "Pause loading an asset category."
            }
        );

        yield return McpServerTool.Create(
            UnpauseAssetCategory,
            new McpServerToolCreateOptions
            {
                Name = "unpause_asset_category",
                Description = "Unpause loading an asset category."
            }
        );

        yield return McpServerTool.Create(
            SearchAssets,
            new McpServerToolCreateOptions
            {
                Name = "search_assets",
                Description = "Search loaded assets in a category."
            }
        );

        yield return McpServerTool.Create(
            GetAssetStyles,
            new McpServerToolCreateOptions
            {
                Name = "get_asset_styles",
                Description = "Get available styles for an asset."
            }
        );

        yield return McpServerTool.Create(
            GetAssetIconAsync,
            new McpServerToolCreateOptions
            {
                Name = "get_asset_icon",
                Description = "Get an asset's icon as PNG."
            }
        );
    }

    private CallToolResult ListAssetCategories()
    {
        var categories = assetLoader.Categories.Select(category => new
        {
            category = category.Category.ToString(),
            loaders = category.Loaders.Select(loader => new
            {
                type = loader.Type.ToString(),
                finishedLoading = loader.FinishedLoading,
                loadedAssets = loader.LoadedAssets,
                totalAssets = loader.TotalAssets,
                isPaused = loader.IsPaused,
                count = loader.Source.Count
            })
        });

        return JsonResult(categories);
    }

    private async Task<CallToolResult> LoadAssetCategoryAsync(EExportType type)
    {
        if (ueParse.Provider is null || !ueParse.FinishedLoading)
            return ErrorResult("CUE4Parse is not finished loading yet. Check status and try again.");

        if (!assetLoader.TryGet(type, out var loader))
            return ErrorResult($"Asset type '{type}' does not have an implemented loader.");

        loader!.Unpause();
        await loader.Load();

        return JsonResult(new
        {
            type = loader.Type.ToString(),
            finishedLoading = loader.FinishedLoading,
            loadedAssets = loader.LoadedAssets,
            totalAssets = loader.TotalAssets,
            isPaused = loader.IsPaused,
            count = loader.Source.Count
        });
    }

    private CallToolResult PauseAssetCategory(EExportType type)
    {
        if (!assetLoader.TryGet(type, out var loader))
            return ErrorResult($"Asset type '{type}' does not have an implemented loader.");

        loader!.Pause();
        return JsonResult(new
        {
            type = loader.Type.ToString(),
            isPaused = loader.IsPaused,
            loadedAssets = loader.LoadedAssets,
            totalAssets = loader.TotalAssets
        });
    }

    private CallToolResult UnpauseAssetCategory(EExportType type)
    {
        if (!assetLoader.TryGet(type, out var loader))
            return ErrorResult($"Asset type '{type}' does not have an implemented loader.");

        loader!.Unpause();
        return JsonResult(new
        {
            type = loader.Type.ToString(),
            isPaused = loader.IsPaused,
            loadedAssets = loader.LoadedAssets,
            totalAssets = loader.TotalAssets
        });
    }

    private CallToolResult SearchAssets(
        EExportType type,
        string? query = null,
        bool useRegex = false,
        int offset = 0,
        int limit = DefaultLimit)
    {
        if (!assetLoader.TryGet(type, out var loader))
            return ErrorResult($"Asset type '{type}' does not have an implemented loader.");

        if (!loader!.FinishedLoading)
        {
            return JsonResult(new
            {
                type = loader.Type.ToString(),
                finishedLoading = false,
                loadedAssets = loader.LoadedAssets,
                totalAssets = loader.TotalAssets,
                message = "Asset category is not loaded yet. Call load_asset_category first."
            });
        }

        Regex? regex = null;
        if (useRegex && !string.IsNullOrEmpty(query))
        {
            try
            {
                regex = new Regex(query, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
            catch (ArgumentException e)
            {
                return ErrorResult($"Invalid regex pattern: {e.Message}");
            }
        }

        var clampedOffset = Math.Max(0, offset);
        var clampedLimit = Math.Clamp(limit, 1, MaxLimit);

        var matches = new List<object>(clampedLimit);
        var totalMatches = 0;

        foreach (var item in loader.Source.Items)
        {
            if (!string.IsNullOrEmpty(query))
            {
                var matched = regex is not null
                    ? regex.IsMatch(item.CreationData.ID) || regex.IsMatch(item.CreationData.DisplayName)
                    : item.CreationData.ID.Contains(query, StringComparison.OrdinalIgnoreCase)
                      || item.CreationData.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase);

                if (!matched) continue;
            }

            if (totalMatches >= clampedOffset && matches.Count < clampedLimit)
            {
                var assetItem = item as AssetItem;
                matches.Add(new
                {
                    id = item.CreationData.ID,
                    displayName = item.CreationData.DisplayName,
                    description = item.CreationData.Description,
                    type = item.CreationData.ExportType.ToString(),
                    isHidden = item.CreationData.IsHidden,
                    season = assetItem?.Season,
                    rarity = assetItem?.Rarity.ToString(),
                    series = assetItem?.Series?.DisplayName.Text
                });
            }

            totalMatches++;
        }

        return JsonResult(new
        {
            totalMatches,
            offset = clampedOffset,
            limit = clampedLimit,
            hasMore = clampedOffset + matches.Count < totalMatches,
            items = matches
        });
    }

    private CallToolResult GetAssetStyles(EExportType type, string id)
    {
        if (!assetLoader.TryGet(type, out var loader))
            return ErrorResult($"Asset type '{type}' does not have an implemented loader.");

        if (!loader!.FinishedLoading)
            return ErrorResult($"Asset category '{loader.Type}' is not loaded yet. Call load_asset_category first.");

        var item = loader.Source.Items
            .OfType<AssetItem>()
            .FirstOrDefault(x => x.CreationData.ID.Equals(id, StringComparison.OrdinalIgnoreCase));

        if (item is null)
            return ErrorResult($"Asset '{id}' not found in '{loader.Type}'.");

        var styleInfo = loader.StyleDictionary.TryGetValue(item.CreationData.DisplayName, out var stylePaths)
            ? new AssetInfo(item, stylePaths)
            : new AssetInfo(item);

        return JsonResult(new
        {
            id = item.CreationData.ID,
            displayName = item.CreationData.DisplayName,
            type = item.CreationData.ExportType.ToString(),
            channels = styleInfo.StyleInfos.Select(channel => new
            {
                name = channel.ChannelName,
                multiSelect = channel.MultiSelect,
                required = channel.RequiredSelection,
                styles = channel.StyleDatas.Select(style => new
                {
                    name = style.StyleName
                })
            })
        });
    }

    private async Task<CallToolResult> GetAssetIconAsync(EExportType type, string id)
    {
        if (ueParse.Provider is null)
            return ErrorResult("CUE4Parse provider is not initialized yet. Check status and try again.");

        if (!assetLoader.TryGet(type, out var loader))
            return ErrorResult($"Asset type '{type}' does not have an implemented loader.");

        if (!loader!.FinishedLoading)
            return ErrorResult($"Asset category '{loader.Type}' is not loaded yet. Call load_asset_category first.");

        var item = loader.Source.Items
            .OfType<AssetItem>()
            .FirstOrDefault(x => x.CreationData.ID.Equals(id, StringComparison.OrdinalIgnoreCase));

        if (item is null)
            return ErrorResult($"Asset '{id}' not found in '{loader.Type}'.");

        var iconPath = item.CreationData.HighResIconPath
                       ?? item.CreationData.LowResIconPath
                       ?? item.CreationData.IconAssetPath;

        if (string.IsNullOrWhiteSpace(iconPath))
            return ErrorResult($"Asset '{id}' has no icon path.");

        var asset = await ueParse.Provider.SafeLoadPackageObjectAsync(iconPath);
        if (asset is not UTexture texture)
            return ErrorResult($"Failed to load icon texture at '{iconPath}'.");

        using var decoded = texture.Decode()?.ToSkBitmap();
        if (decoded is null)
            return ErrorResult($"Failed to decode icon texture '{texture.Name}'.");

        using var image = SKImage.FromBitmap(decoded);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        if (data is null)
            return ErrorResult($"Failed to encode icon texture '{texture.Name}' as PNG.");

        var metadata = JsonConvert.SerializeObject(new
        {
            id = item.CreationData.ID,
            displayName = item.CreationData.DisplayName,
            type = item.CreationData.ExportType.ToString(),
            iconPath,
            width = decoded.Width,
            height = decoded.Height,
            format = texture.Format.ToString()
        }, Formatting.Indented);

        return new CallToolResult
        {
            Content =
            [
                new TextContentBlock { Text = metadata },
                ImageContentBlock.FromBytes(data.ToArray(), "image/png")
            ]
        };
    }
}
