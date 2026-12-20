using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CUE4Parse_Conversion.Textures;
using CUE4Parse.UE4.Assets.Exports.Paper2D;
using CUE4Parse.UE4.Assets.Exports.Texture;
using FortnitePorting.CUE4Parse.Models.Unreal.VirtualTexture;
using FortnitePorting.Services;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Newtonsoft.Json;
using SkiaSharp;

namespace FortnitePorting.Models.Mcp.Sources;

public class FilesToolSource(
    FilesService files,
    CUE4ParseService ueParse,
    ExportService exporter) : McpToolSourceBase
{
    public override IEnumerable<McpServerTool> GetTools()
    {
        yield return McpServerTool.Create(
            SearchFiles,
            new McpServerToolCreateOptions
            {
                Name = "search_files",
                Description = "Search mounted game files."
            }
        );

        yield return McpServerTool.Create(
            SearchAssetRegistry,
            new McpServerToolCreateOptions
            {
                Name = "search_asset_registry",
                Description = "Search the asset registry."
            }
        );

        yield return McpServerTool.Create(
            ReadPackageProperties,
            new McpServerToolCreateOptions
            {
                Name = "read_package_properties",
                Description = "Read serialized export properties of a package."
            }
        );

        yield return McpServerTool.Create(
            DecodeTextureAsync,
            new McpServerToolCreateOptions
            {
                Name = "decode_texture",
                Description = "Decode a texture asset as PNG."
            }
        );
    }

    private CallToolResult SearchFiles(
        string? query = null,
        bool useRegex = false,
        string? pathPrefix = null,
        string? vfsContainer = null,
        int offset = 0,
        int limit = DefaultLimit)
    {
        if (ueParse.Provider is null)
            return ErrorResult("CUE4Parse provider is not initialized yet. Check status and try again.");

        if (files.IsLoading)
        {
            return JsonResult(new
            {
                isLoading = true,
                loadedFiles = files.LoadedFiles,
                totalFiles = files.TotalFiles,
                percentage = files.LoadingPercentageText,
                message = "File list is still loading. Try again shortly."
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

        foreach (var item in files.FlatViewAssetCache.Items)
        {
            if (!string.IsNullOrWhiteSpace(pathPrefix) && !item.Path.StartsWith(pathPrefix, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrWhiteSpace(vfsContainer) && !item.VfsName.Contains(vfsContainer, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrEmpty(query))
            {
                var matched = regex?.IsMatch(item.Path) ?? item.Path.Contains(query, StringComparison.OrdinalIgnoreCase);

                if (!matched) continue;
            }

            if (totalMatches >= clampedOffset && matches.Count < clampedLimit)
            {
                matches.Add(new
                {
                    path = item.Path,
                    vfsName = item.VfsName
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

    private CallToolResult SearchAssetRegistry(
        string? className = null,
        string? nameContains = null,
        string? pathContains = null,
        int offset = 0,
        int limit = DefaultLimit)
    {
        if (ueParse.Provider is null || !ueParse.FinishedLoading)
            return ErrorResult("CUE4Parse is not finished loading yet. Check status and try again.");

        var clampedOffset = Math.Max(0, offset);
        var clampedLimit = Math.Clamp(limit, 1, MaxLimit);

        var matches = new List<object>(clampedLimit);
        var totalMatches = 0;

        foreach (var assetData in ueParse.AssetRegistry)
        {
            var assetClass = assetData.AssetClass.Text;
            var assetName = assetData.AssetName.Text;
            var packageName = assetData.PackageName.Text;

            if (!string.IsNullOrWhiteSpace(className) && !assetClass.Contains(className, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrWhiteSpace(nameContains) && !assetName.Contains(nameContains, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!string.IsNullOrWhiteSpace(pathContains) && !packageName.Contains(pathContains, StringComparison.OrdinalIgnoreCase))
                continue;

            if (totalMatches >= clampedOffset && matches.Count < clampedLimit)
            {
                matches.Add(new
                {
                    objectPath = assetData.ObjectPath,
                    packageName,
                    assetName,
                    assetClass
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

    private CallToolResult ReadPackageProperties(
        string path,
        int? exportIndex = null,
        int maxChars = DefaultMaxChars)
    {
        if (ueParse.Provider is null)
            return ErrorResult("CUE4Parse provider is not initialized yet. Check status and try again.");

        if (string.IsNullOrWhiteSpace(path))
            return ErrorResult("Package path is required.");

        var fixedPath = exporter.FixPath(path);
        if (!ueParse.Provider.TryLoadObjectExports(fixedPath, out var exports) &&
            !ueParse.Provider.TryLoadObjectExports(path, out exports))
        {
            return ErrorResult($"Failed to load package exports for '{path}'.");
        }

        var exportList = exports.ToList();
        object target = exportList;
        if (exportIndex is { } idx)
        {
            if (idx < 0 || idx >= exportList.Count)
                return ErrorResult($"Export index {idx} is out of range (package has {exportList.Count} exports).");

            target = exportList[idx];
        }

        var clampedMaxChars = Math.Clamp(maxChars, 1_000, MaxAllowedChars);
        var json = JsonConvert.SerializeObject(target, Formatting.Indented);
        var truncated = json.Length > clampedMaxChars;
        var outputJson = truncated ? json[..clampedMaxChars] : json;

        var metadata = JsonConvert.SerializeObject(new
        {
            path = fixedPath,
            exportCount = exportList.Count,
            exportIndex,
            exportTypes = exportList.Select((export, index) => new
            {
                index,
                name = export.Name,
                type = export.ExportType
            }),
            totalChars = json.Length,
            truncated
        }, Formatting.Indented);

        return new CallToolResult
        {
            Content =
            [
                new TextContentBlock { Text = metadata },
                new TextContentBlock { Text = truncated ? $"{outputJson}\n... (truncated from {json.Length} chars)" : outputJson }
            ]
        };
    }

    private async Task<CallToolResult> DecodeTextureAsync(string path)
    {
        if (ueParse.Provider is null)
            return ErrorResult("CUE4Parse provider is not initialized yet. Check status and try again.");

        if (string.IsNullOrWhiteSpace(path))
            return ErrorResult("Texture path is required.");

        var fixedPath = exporter.FixPath(path);
        var asset = await ueParse.Provider.SafeLoadPackageObjectAsync(fixedPath);
        if (asset is null)
            return ErrorResult($"Failed to load asset at '{path}'.");

        asset = asset switch
        {
            UVirtualTextureBuilder vtb => vtb.Texture.Load<UVirtualTexture2D>(),
            UPaperSprite sprite => sprite.BakedSourceTexture?.Load<UTexture2D>(),
            _ => asset
        };

        if (asset is not UTexture texture)
            return ErrorResult($"Asset at '{path}' is not a texture (loaded type: {asset?.ExportType ?? "null"}).");

        using var decoded = texture.Decode()?.ToSkBitmap();
        if (decoded is null)
            return ErrorResult($"Failed to decode texture '{texture.Name}'.");

        using var image = SKImage.FromBitmap(decoded);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        if (data is null)
            return ErrorResult($"Failed to encode texture '{texture.Name}' as PNG.");

        var metadata = JsonConvert.SerializeObject(new
        {
            path = fixedPath,
            name = texture.Name,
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
