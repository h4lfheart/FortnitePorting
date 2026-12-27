using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using CUE4Parse.UE4.Assets.Exports.Material;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Objects.Core.Math;
using SkiaSharp;

namespace FortnitePorting.Exporting.Minecraft;

/// <summary>
/// Packs Fortnite material diffuse maps into one power-of-two PNG atlas for
/// Blockbench/Figura. Entries are keyed by mesh path plus material slot so
/// different outfits can reuse textures without colliding slot indices.
/// </summary>
public sealed class FiguraTextureAtlasBuilder : IDisposable
{
    private const int AtlasWidth = 2048;
    private const int MaximumAtlasHeight = 4096;
    private const int MaximumSourceSide = 512;
    private const int Padding = 4;

    private readonly Dictionary<string, SKBitmap> _textures = new(StringComparer.Ordinal);
    private Dictionary<string, AtlasRegion>? _regions;
    private bool _disposed;

    public readonly record struct AtlasRegion(int X, int Y, int Width, int Height)
    {
        public Vector2 Map(Vector2 normalizedUv)
        {
            return new Vector2(
                X + Math.Clamp(normalizedUv.X, 0f, 1f) * Width,
                Y + Math.Clamp(normalizedUv.Y, 0f, 1f) * Height);
        }
    }

    public readonly record struct AtlasResult(byte[] Png, int Width, int Height);

    public void AddTexture(string key, SKBitmap bitmap)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(bitmap);

        if (bitmap.Width <= 0 || bitmap.Height <= 0)
        {
            bitmap.Dispose();
            throw new InvalidDataException($"Texture '{key}' has invalid dimensions.");
        }

        if (_textures.ContainsKey(key))
        {
            bitmap.Dispose();
            return;
        }

        _textures.Add(key, bitmap);
        _regions = null;
    }

    public void AddSolidColor(string key, FLinearColor? color)
    {
        var c = color ?? new FLinearColor(1f, 1f, 1f, 1f);
        var skColor = new SKColor(ToByte(c.R), ToByte(c.G), ToByte(c.B), ToByte(c.A));
        var bitmap = new SKBitmap(16, 16, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        bitmap.Erase(skColor);
        AddTexture(key, bitmap);
    }

    public AtlasResult Build()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_textures.Count == 0)
            AddSolidColor("__default", null);

        var prepared = _textures
            .Select(pair => new PackedTexture(pair.Key, pair.Value, ScaledSize(pair.Value)))
            .OrderByDescending(entry => entry.Size.Height)
            .ThenByDescending(entry => entry.Size.Width)
            .ToArray();

        var x = Padding;
        var y = Padding;
        var rowHeight = 0;
        var usedHeight = Padding;
        var regions = new Dictionary<string, AtlasRegion>(prepared.Length, StringComparer.Ordinal);

        foreach (var entry in prepared)
        {
            var width = entry.Size.Width;
            var height = entry.Size.Height;

            if (width + Padding * 2 > AtlasWidth)
                throw new InvalidDataException($"Texture '{entry.Key}' is wider than the Figura atlas.");

            if (x + width + Padding > AtlasWidth)
            {
                y += rowHeight + Padding;
                x = Padding;
                rowHeight = 0;
            }

            if (y + height + Padding > MaximumAtlasHeight)
                throw new InvalidDataException(
                    $"The Figura texture atlas would exceed {AtlasWidth}x{MaximumAtlasHeight}. " +
                    "Reduce the number or resolution of outfit materials.");

            regions.Add(entry.Key, new AtlasRegion(x, y, width, height));
            x += width + Padding;
            rowHeight = Math.Max(rowHeight, height);
            usedHeight = Math.Max(usedHeight, y + height + Padding);
        }

        var atlasHeight = NextPowerOfTwo(Math.Max(64, usedHeight));
        atlasHeight = Math.Min(atlasHeight, MaximumAtlasHeight);
        if (usedHeight > atlasHeight)
            throw new InvalidDataException("The generated Figura atlas exceeds the supported texture height.");

        using var atlas = new SKBitmap(AtlasWidth, atlasHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        atlas.Erase(SKColors.White);

        using (var canvas = new SKCanvas(atlas))
        using (var paint = new SKPaint { IsAntialias = false, FilterQuality = SKFilterQuality.High })
        {
            foreach (var entry in prepared)
            {
                var region = regions[entry.Key];
                var destination = new SKRect(
                    region.X, region.Y,
                    region.X + region.Width, region.Y + region.Height);

                canvas.DrawBitmap(entry.Source, destination, paint);
            }

            canvas.Flush();
        }

        using var image = SKImage.FromBitmap(atlas);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        if (data is null)
            throw new InvalidDataException("SkiaSharp failed to encode the Figura texture atlas.");

        _regions = regions;
        return new AtlasResult(data.ToArray(), AtlasWidth, atlasHeight);
    }

    public AtlasRegion GetRegion(string key)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_regions is null)
            throw new InvalidOperationException("Build the atlas before requesting texture regions.");

        return _regions.TryGetValue(key, out var region)
            ? region
            : throw new KeyNotFoundException($"Texture atlas does not contain material '{key}'.");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        foreach (var bitmap in _textures.Values)
            bitmap.Dispose();

        _textures.Clear();
        _regions = null;
    }

    private static SKSizeI ScaledSize(SKBitmap bitmap)
    {
        var scale = Math.Min(1f, MaximumSourceSide / (float)Math.Max(bitmap.Width, bitmap.Height));
        return new SKSizeI(
            Math.Max(1, (int)Math.Round(bitmap.Width * scale)),
            Math.Max(1, (int)Math.Round(bitmap.Height * scale)));
    }

    private static int NextPowerOfTwo(int value)
    {
        var result = 1;
        while (result < value && result < MaximumAtlasHeight)
            result <<= 1;
        return result;
    }

    private static byte ToByte(float value)
    {
        if (!float.IsFinite(value)) return byte.MaxValue;
        return (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, byte.MaxValue);
    }

    private sealed record PackedTexture(string Key, SKBitmap Source, SKSizeI Size);
}
