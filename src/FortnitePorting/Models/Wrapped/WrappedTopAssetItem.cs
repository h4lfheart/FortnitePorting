using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.Utils;
using CUE4Parse_Conversion.Textures;
using FortnitePorting.Extensions;
using FortnitePorting.Services;
using SkiaSharp;

namespace FortnitePorting.Models.Wrapped;

public partial class WrappedTopAssetItem(int rank, string objectPath, long exportCount) : ObservableObject
{
    private sealed record CachedAssetIcon(Bitmap Bitmap, SKBitmap SkiaBitmap);

    private static readonly Dictionary<string, CachedAssetIcon> CachedIcons = new(StringComparer.OrdinalIgnoreCase);

    public int Rank { get; } = rank;
    public string ObjectPath { get; } = objectPath;
    public long ExportCount { get; } = exportCount;
    public string Id => ObjectPath.SubstringAfterLast("/").SubstringBefore(".");

    [ObservableProperty] private string _displayName = objectPath.SubstringAfterLast("/").SubstringBefore(".");
    [ObservableProperty] private Bitmap? _iconBitmap;
    public SKBitmap? IconSkiaBitmap { get; private set; }

    public async Task LoadAsync(AssetLoaderService assetLoading, CUE4ParseService ueParse)
    {
        var assetLoaders = assetLoading.Categories
            .SelectMany(category => category.Loaders)
            .ToArray();

        if (ObjectPath.StartsWith("Custom/", StringComparison.OrdinalIgnoreCase))
        {
            var customName = ObjectPath.SubstringAfter("/");
            DisplayName = customName;

            var customAsset = assetLoaders
                .SelectMany(loader => loader.CustomAssets)
                .FirstOrDefault(asset => asset.Name.Equals(customName, StringComparison.OrdinalIgnoreCase));

            if (customAsset is null)
            {
                SetFallbackIcon();
                return;
            }

            IconSkiaBitmap = customAsset.IconBitmap;
            IconBitmap = customAsset.IconBitmap.ToWriteableBitmap();
            CachedIcons[ObjectPath] = new CachedAssetIcon(IconBitmap, IconSkiaBitmap);
            return;
        }

        if (!ueParse.FinishedLoading)
        {
            SetFallbackIcon();
            return;
        }

        var asset = await ueParse.Provider.SafeLoadPackageObjectAsync(ObjectPath);
        if (asset is null)
        {
            SetFallbackIcon();
            return;
        }

        var assetLoader = assetLoaders.FirstOrDefault(loader => loader.ClassNames.Contains(asset.ExportType));
        if (assetLoader is null)
        {
            DisplayName = Id;
            IconBitmap = asset.GetEditorIconBitmap() ?? DefaultIcon();
            return;
        }

        if (CachedIcons.TryGetValue(ObjectPath, out var cached))
        {
            IconBitmap = cached.Bitmap;
            IconSkiaBitmap = cached.SkiaBitmap;
        }
        else
        {
            var iconPath = assetLoader.LowResIconHandler(asset) ?? assetLoader.HighResIconHandler(asset);
            var icon = await ueParse.Provider.SafeLoadPackageObjectAsync<UTexture2D>(iconPath);
            var decoded = icon?.Decode();
            if (decoded is not null)
            {
                IconSkiaBitmap = decoded.ToSkBitmap();
                IconBitmap = decoded.ToWriteableBitmap();
                CachedIcons[ObjectPath] = new CachedAssetIcon(IconBitmap, IconSkiaBitmap);
            }
            else
            {
                IconBitmap = asset.GetEditorIconBitmap() ?? DefaultIcon();
            }
        }

        DisplayName = assetLoader.DisplayNameHandler(asset) ?? Id;
    }

    private void SetFallbackIcon()
    {
        DisplayName = Id;
        IconBitmap = DefaultIcon();
    }

    private static Bitmap DefaultIcon() =>
        ImageExtensions.AvaresBitmap("avares://FortnitePorting/Assets/Unreal/DataAsset_64x.png");
}
