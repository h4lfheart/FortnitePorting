using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse_Conversion.Textures;
using FortnitePorting.CUE4Parse.Extensions;
using FortnitePorting.Application;
using FortnitePorting.Framework;
using FortnitePorting.Services;
using Newtonsoft.Json;
using Serilog;
using SkiaSharp;

namespace FortnitePorting.Services;

/// <summary>
/// Extracts a bounded set of UI-related textures from the configured local Fortnite installation.
/// This does not execute or translate Unreal UMG/Widget Blueprints.
/// </summary>
public partial class LockerUiCompilerService(CUE4ParseService ueParse) : ObservableObject, IService
{
    private const int MaxTextureCount = 220;
    private const int MaxParallelLoads = 4;

    private readonly CUE4ParseService _ueParse = ueParse;

    [ObservableProperty] private bool _isCompiled;
    [ObservableProperty] private bool _isCompiling;
    [ObservableProperty] private int _processedAssets;
    [ObservableProperty] private int _totalAssets;
    [ObservableProperty] private int _compiledAssetCount;
    [ObservableProperty] private string _statusMessage = "Local UI resources have not been prepared yet.";

    private string OutputDirectory => Path.Combine(AppServices.App.DataFolder.FullName, "LockerUI");
    private string ManifestPath => Path.Combine(OutputDirectory, "manifest.json");

    public async Task LoadStatusAsync()
    {
        if (!File.Exists(ManifestPath))
        {
            IsCompiled = false;
            CompiledAssetCount = 0;
            StatusMessage = "First-start setup required: prepare the local UI textures.";
            return;
        }

        try
        {
            var json = await File.ReadAllTextAsync(ManifestPath);
            var manifest = JsonConvert.DeserializeObject<LockerUiManifest>(json);

            IsCompiled = manifest?.Assets is { Count: > 0 };
            CompiledAssetCount = manifest?.Assets.Count ?? 0;
            StatusMessage = IsCompiled
                ? $"{CompiledAssetCount:N0} local UI textures prepared."
                : "The previous UI texture manifest was empty. Run the compiler again.";
        }
        catch (Exception exception)
        {
            Log.Warning(exception, "Could not read the Locker UI manifest");
            IsCompiled = false;
            CompiledAssetCount = 0;
            StatusMessage = "The local UI manifest could not be read. Run the compiler again.";
        }
    }

    public async Task CompileAsync(CancellationToken cancellationToken = default)
    {
        if (IsCompiling)
            return;

        if (!_ueParse.FinishedLoading || _ueParse.Provider is null)
            throw new InvalidOperationException("The Fortnite asset provider is not ready. Finish the local installation setup first.");

        IsCompiling = true;
        IsCompiled = false;
        ProcessedAssets = 0;
        CompiledAssetCount = 0;
        StatusMessage = "Scanning the local asset registry for Locker and frontend textures...";

        try
        {
            Directory.CreateDirectory(OutputDirectory);

            var candidates = _ueParse.AssetRegistry
                .Where(asset => string.Equals(asset.AssetClass.Text, "Texture2D", StringComparison.OrdinalIgnoreCase))
                .Where(IsLockerUiTexture)
                .OrderBy(asset => GetPriority(GetSearchPath(asset)))
                .ThenBy(asset => asset.AssetName.Text, StringComparer.OrdinalIgnoreCase)
                .Take(MaxTextureCount)
                .ToArray();

            TotalAssets = candidates.Length;
            if (candidates.Length == 0)
            {
                StatusMessage = "No matching UI textures were found in the selected local Fortnite installation.";
                return;
            }

            var extracted = new ConcurrentBag<LockerUiAssetEntry>();
            using var semaphore = new SemaphoreSlim(MaxParallelLoads, MaxParallelLoads);

            var tasks = candidates.Select(async asset =>
            {
                await semaphore.WaitAsync(cancellationToken);
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var texture = await _ueParse.Provider.SafeLoadPackageObjectAsync<UTexture2D>(asset.ObjectPath);
                    if (texture is null)
                        return;

                    using var bitmap = texture.Decode(maxMipSize: 512)?.ToSkBitmap();
                    if (bitmap is null)
                        return;

                    using var png = bitmap.Encode(SKEncodedImageFormat.Png, 90);
                    if (png is null)
                        return;

                    var objectPath = asset.ObjectPath;
                    var safeName = MakeSafeFileName(asset.AssetName.Text);
                    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(objectPath)))[..12];
                    var relativePath = Path.Combine("Textures", $"{safeName}-{hash}.png");
                    var outputPath = Path.Combine(OutputDirectory, relativePath);

                    Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
                    await File.WriteAllBytesAsync(outputPath, png.ToArray(), cancellationToken);

                    extracted.Add(new LockerUiAssetEntry
                    {
                        Name = asset.AssetName.Text,
                        PackagePath = asset.PackageName.Text,
                        ObjectPath = objectPath,
                        RelativePath = relativePath.Replace('\\', '/')
                    });
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    Log.Debug(exception, "Could not compile local Locker UI texture {ObjectPath}", asset.ObjectPath);
                }
                finally
                {
                    semaphore.Release();
                    TaskService.PostDispatcher(() =>
                    {
                        ProcessedAssets++;
                        StatusMessage = $"Preparing local UI textures: {ProcessedAssets:N0}/{TotalAssets:N0}";
                    });
                }
            }).ToArray();

            await Task.WhenAll(tasks);
            cancellationToken.ThrowIfCancellationRequested();

            var entries = extracted
                .OrderBy(entry => entry.PackagePath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (entries.Count == 0)
            {
                StatusMessage = "The scan finished, but none of the matching UI textures could be decoded.";
                return;
            }

            var manifest = new LockerUiManifest
            {
                CreatedUtc = DateTimeOffset.UtcNow,
                GameVersion = _ueParse.Provider.Versions.Game.ToString(),
                Assets = entries
            };

            var json = JsonConvert.SerializeObject(manifest, Formatting.Indented);
            var tempManifest = ManifestPath + ".tmp";
            await File.WriteAllTextAsync(tempManifest, json, cancellationToken);
            File.Move(tempManifest, ManifestPath, overwrite: true);

            CompiledAssetCount = entries.Count;
            IsCompiled = true;
            StatusMessage = $"{CompiledAssetCount:N0} local UI textures prepared. The simulator can now use this local resource catalog.";
        }
        finally
        {
            IsCompiling = false;
        }
    }

    private static bool IsLockerUiTexture(FPartialAssetData asset)
    {
        var path = GetSearchPath(asset);
        return path.Contains("/UI/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/Frontend/", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Locker", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Lobby", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Cosmetic", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Athena", StringComparison.OrdinalIgnoreCase);
    }

    private static int GetPriority(string path)
    {
        if (path.Contains("Locker", StringComparison.OrdinalIgnoreCase)) return 0;
        if (path.Contains("Frontend", StringComparison.OrdinalIgnoreCase)) return 1;
        if (path.Contains("/UI/", StringComparison.OrdinalIgnoreCase)) return 2;
        if (path.Contains("Lobby", StringComparison.OrdinalIgnoreCase)) return 3;
        if (path.Contains("Cosmetic", StringComparison.OrdinalIgnoreCase)) return 4;
        return 5;
    }

    private static string GetSearchPath(FPartialAssetData asset)
        => $"{asset.PackageName.Text}/{asset.AssetName.Text}";

    private static string MakeSafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
        safe = safe.Trim('.', ' ');
        if (safe.Length > 72)
            safe = safe[..72];

        return string.IsNullOrWhiteSpace(safe) ? "ui-texture" : safe;
    }

    private sealed class LockerUiManifest
    {
        public DateTimeOffset CreatedUtc { get; set; }
        public string GameVersion { get; set; } = string.Empty;
        public List<LockerUiAssetEntry> Assets { get; set; } = [];
    }

    private sealed class LockerUiAssetEntry
    {
        public string Name { get; set; } = string.Empty;
        public string PackagePath { get; set; } = string.Empty;
        public string ObjectPath { get; set; } = string.Empty;
        public string RelativePath { get; set; } = string.Empty;
    }
}
