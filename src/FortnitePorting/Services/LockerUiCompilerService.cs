using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse_Conversion.Textures;
using FortnitePorting.CUE4Parse.Extensions;
using FortnitePorting.Application;
using FortnitePorting.Extensions;
using FortnitePorting.Framework;
using Newtonsoft.Json;
using Serilog;
using SkiaSharp;

namespace FortnitePorting.Services;

/// <summary>
/// Builds a local resource catalog for the native Locker UI.
/// Texture assets are decoded locally; UMG WidgetBlueprints are indexed as metadata because
/// their runtime bindings and game-specific behavior cannot be executed by Avalonia.
/// Nothing from the local game installation is uploaded or copied into the repository.
/// </summary>
public partial class LockerUiCompilerService(CUE4ParseService ueParse) : ObservableObject, IService
{
    private const int ManifestSchemaVersion = 2;
    private const int MaxTextureCount = 384;
    private const int MaxWidgetBlueprintCount = 96;
    private const int MaxParallelTextureLoads = 4;
    private const int MaxWidgetTypeNames = 24;

    private readonly CUE4ParseService _ueParse = ueParse;

    [ObservableProperty] private bool _isCompiled;
    [ObservableProperty] private bool _isCompiling;
    [ObservableProperty] private int _processedAssets;
    [ObservableProperty] private int _totalAssets;
    [ObservableProperty] private int _compiledAssetCount;
    [ObservableProperty] private int _compiledTextureCount;
    [ObservableProperty] private int _cataloguedWidgetCount;
    [ObservableProperty] private string _gameVersion = string.Empty;
    [ObservableProperty] private string _statusMessage = "Local UI resources have not been prepared yet.";
    [ObservableProperty] private Bitmap? _featuredTexture;

    public string ResourceSummary =>
        $"{CompiledTextureCount:N0} textures  ·  {CataloguedWidgetCount:N0} Widget Blueprints";

    private string OutputDirectory => Path.Combine(AppServices.App.DataFolder.FullName, "LockerUI");
    private string ManifestPath => Path.Combine(OutputDirectory, "manifest.json");
    private string StagingDirectory => OutputDirectory + ".staging";

    public async Task LoadStatusAsync()
    {
        if (!File.Exists(ManifestPath))
        {
            ResetManifestState();
            StatusMessage = "First-start setup required: compile the local Locker UI resources.";
            return;
        }

        try
        {
            var json = await File.ReadAllTextAsync(ManifestPath);
            var manifest = JsonConvert.DeserializeObject<LockerUiManifest>(json);
            if (manifest is null || manifest.SchemaVersion < ManifestSchemaVersion)
            {
                ResetManifestState();
                StatusMessage = "The local UI catalog needs to be rebuilt with the current compiler.";
                return;
            }

            var textureFilesValid = manifest.Assets.All(entry =>
                File.Exists(GetOutputPath(entry.RelativePath)));
            var hasResources = manifest.Assets.Count > 0 || manifest.Widgets.Count > 0;

            if (!textureFilesValid || !hasResources)
            {
                ResetManifestState();
                StatusMessage = "The local UI catalog is incomplete. Run the compiler again.";
                return;
            }

            CompiledTextureCount = manifest.Assets.Count;
            CataloguedWidgetCount = manifest.Widgets.Count;
            CompiledAssetCount = CompiledTextureCount + CataloguedWidgetCount;
            GameVersion = manifest.GameVersion;
            IsCompiled = true;
            StatusMessage = $"Local Locker catalog ready: {CompiledTextureCount:N0} textures and {CataloguedWidgetCount:N0} widget blueprints.";
            LoadFeaturedTexture(manifest);
            OnPropertyChanged(nameof(ResourceSummary));
        }
        catch (Exception exception)
        {
            Log.Warning(exception, "Could not read the Locker UI manifest");
            ResetManifestState();
            StatusMessage = "The local UI catalog could not be read. Run the compiler again.";
        }
    }

    public async Task CompileAsync(CancellationToken cancellationToken = default)
    {
        if (IsCompiling)
            return;

        if (!_ueParse.FinishedLoading || _ueParse.Provider is null)
            throw new InvalidOperationException("The Fortnite asset provider is not ready. Finish the local installation setup first.");

        IsCompiling = true;
        ProcessedAssets = 0;
        TotalAssets = 0;
        StatusMessage = "Scanning the local asset registry for Locker textures and widget blueprints...";

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var registry = _ueParse.AssetRegistry.ToArray();
            var textureCandidates = registry
                .Where(asset => string.Equals(asset.AssetClass.Text, "Texture2D", StringComparison.OrdinalIgnoreCase))
                .Where(IsRelevantUiAsset)
                .OrderBy(asset => GetPriority(GetSearchPath(asset)))
                .ThenBy(asset => asset.AssetName.Text, StringComparer.OrdinalIgnoreCase)
                .Take(MaxTextureCount)
                .ToArray();

            var widgetCandidates = registry
                .Where(asset => IsWidgetBlueprintClass(asset.AssetClass.Text))
                .Where(IsRelevantUiAsset)
                .OrderBy(asset => GetPriority(GetSearchPath(asset)))
                .ThenBy(asset => asset.AssetName.Text, StringComparer.OrdinalIgnoreCase)
                .Take(MaxWidgetBlueprintCount)
                .ToArray();

            TotalAssets = textureCandidates.Length + widgetCandidates.Length;
            if (TotalAssets == 0)
            {
                StatusMessage = "No matching Locker or frontend assets were found in the selected local installation.";
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(OutputDirectory)!);
            if (Directory.Exists(StagingDirectory))
                Directory.Delete(StagingDirectory, recursive: true);
            Directory.CreateDirectory(Path.Combine(StagingDirectory, "Textures"));

            var processed = 0;
            void ReportProgress(string phase)
            {
                var current = Interlocked.Increment(ref processed);
                if (current % 4 != 0 && current != TotalAssets)
                    return;

                TaskService.PostDispatcher(() =>
                {
                    ProcessedAssets = current;
                    StatusMessage = $"{phase}: {current:N0}/{TotalAssets:N0}";
                });
            }

            var widgetEntries = new List<LockerUiWidgetEntry>(widgetCandidates.Length);
            foreach (var asset in widgetCandidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                widgetEntries.Add(await ReadWidgetDescriptorAsync(asset, cancellationToken));
                ReportProgress("Indexing Unreal UI widgets");
            }

            var extracted = new ConcurrentBag<LockerUiTextureEntry>();
            using var semaphore = new SemaphoreSlim(MaxParallelTextureLoads, MaxParallelTextureLoads);

            var textureTasks = textureCandidates.Select(async asset =>
            {
                await semaphore.WaitAsync(cancellationToken);
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var texture = await _ueParse.Provider!.SafeLoadPackageObjectAsync<UTexture2D>(asset.ObjectPath);
                    if (texture is null)
                        return;

                    using var bitmap = texture.Decode(maxMipSize: 768)?.ToSkBitmap();
                    if (bitmap is null)
                        return;

                    using var png = bitmap.Encode(SKEncodedImageFormat.Png, 92);
                    if (png is null)
                        return;

                    var objectPath = asset.ObjectPath;
                    var safeName = MakeSafeFileName(asset.AssetName.Text);
                    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(objectPath)))[..12];
                    var relativePath = $"Textures/{safeName}-{hash}.png";
                    var outputPath = Path.Combine(StagingDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));

                    await File.WriteAllBytesAsync(outputPath, png.ToArray(), cancellationToken);
                    extracted.Add(new LockerUiTextureEntry
                    {
                        Name = asset.AssetName.Text,
                        PackagePath = asset.PackageName.Text,
                        ObjectPath = objectPath,
                        RelativePath = relativePath,
                        Category = GetTextureCategory(GetSearchPath(asset)),
                        Width = bitmap.Width,
                        Height = bitmap.Height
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
                    ReportProgress("Compiling local UI textures");
                }
            }).ToArray();

            await Task.WhenAll(textureTasks);
            cancellationToken.ThrowIfCancellationRequested();

            var textureEntries = extracted
                .OrderBy(entry => GetPriority(entry.PackagePath + "/" + entry.Name))
                .ThenBy(entry => entry.PackagePath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (textureEntries.Count == 0 && widgetEntries.Count == 0)
            {
                StatusMessage = "The scan finished, but no matching UI resources could be prepared.";
                return;
            }

            var manifest = new LockerUiManifest
            {
                SchemaVersion = ManifestSchemaVersion,
                CompilerVersion = "2.0.0",
                CreatedUtc = DateTimeOffset.UtcNow,
                GameVersion = _ueParse.Provider!.Versions.Game.ToString(),
                Assets = textureEntries,
                Widgets = widgetEntries
            };

            var stagingManifestPath = Path.Combine(StagingDirectory, "manifest.json");
            var manifestJson = JsonConvert.SerializeObject(manifest, Formatting.Indented);
            await File.WriteAllTextAsync(stagingManifestPath, manifestJson, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            ReplaceOutputDirectory();

            CompiledTextureCount = textureEntries.Count;
            CataloguedWidgetCount = widgetEntries.Count;
            CompiledAssetCount = CompiledTextureCount + CataloguedWidgetCount;
            GameVersion = manifest.GameVersion;
            IsCompiled = true;
            LoadFeaturedTexture(manifest);
            OnPropertyChanged(nameof(ResourceSummary));
            StatusMessage = $"Locker UI resources prepared: {CompiledTextureCount:N0} textures and {CataloguedWidgetCount:N0} widget blueprints.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "UI resource compilation was cancelled. The previous catalog, if present, was kept.";
            throw;
        }
        catch (Exception exception)
        {
            Log.Error(exception, "Failed to compile local Locker UI resources");
            StatusMessage = $"UI resource compilation failed: {exception.Message}";
            throw;
        }
        finally
        {
            IsCompiling = false;
            if (Directory.Exists(StagingDirectory))
            {
                try
                {
                    Directory.Delete(StagingDirectory, recursive: true);
                }
                catch (Exception exception)
                {
                    Log.Warning(exception, "Could not remove the temporary Locker UI staging directory");
                }
            }
        }
    }

    private async Task<LockerUiWidgetEntry> ReadWidgetDescriptorAsync(
        FPartialAssetData asset,
        CancellationToken cancellationToken)
    {
        var entry = new LockerUiWidgetEntry
        {
            Name = asset.AssetName.Text,
            PackagePath = asset.PackageName.Text,
            ObjectPath = asset.ObjectPath,
            Category = GetWidgetCategory(GetSearchPath(asset))
        };

        try
        {
            var widgetBlueprint = await _ueParse.Provider!.SafeLoadPackageObjectAsync<UObject>(asset.ObjectPath);
            var widgetTree = widgetBlueprint?.GetOrDefault<UObject?>("WidgetTree");
            if (widgetTree is null)
                return entry;

            cancellationToken.ThrowIfCancellationRequested();

            var rootWidget = widgetTree.GetOrDefault<UObject?>("RootWidget");
            var allWidgets = widgetTree.GetOrDefault<UObject[]>("AllWidgets", []);

            entry.RootWidgetType = rootWidget?.ExportType ?? string.Empty;
            entry.WidgetCount = allWidgets.Length;
            entry.WidgetTypes = allWidgets
                .Select(widget => widget.ExportType)
                .Where(type => !string.IsNullOrWhiteSpace(type))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxWidgetTypeNames)
                .ToList();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Some Fortnite widget assets cannot be deserialized without their game-specific classes.
            // Keep the registry descriptor so the native Locker can still catalog the asset.
            Log.Debug(exception, "Could not inspect local Widget Blueprint {ObjectPath}", asset.ObjectPath);
        }

        return entry;
    }

    private void ReplaceOutputDirectory()
    {
        var backupDirectory = OutputDirectory + ".previous";
        if (Directory.Exists(backupDirectory))
            Directory.Delete(backupDirectory, recursive: true);

        var hadPreviousOutput = Directory.Exists(OutputDirectory);
        if (hadPreviousOutput)
            Directory.Move(OutputDirectory, backupDirectory);

        try
        {
            Directory.Move(StagingDirectory, OutputDirectory);
        }
        catch
        {
            if (hadPreviousOutput && Directory.Exists(backupDirectory) && !Directory.Exists(OutputDirectory))
                Directory.Move(backupDirectory, OutputDirectory);
            throw;
        }

        if (Directory.Exists(backupDirectory))
        {
            try
            {
                Directory.Delete(backupDirectory, recursive: true);
            }
            catch (Exception exception)
            {
                Log.Warning(exception, "Could not clean up the previous Locker UI resource catalog");
            }
        }
    }

    private void LoadFeaturedTexture(LockerUiManifest manifest)
    {
        FeaturedTexture?.Dispose();
        FeaturedTexture = null;

        var featuredEntry = manifest.Assets
            .Where(entry => entry.Category == "Background")
            .OrderBy(entry => GetPriority(entry.PackagePath + "/" + entry.Name))
            .FirstOrDefault();

        if (featuredEntry is null)
            return;

        var path = GetOutputPath(featuredEntry.RelativePath);
        if (!File.Exists(path))
            return;

        try
        {
            FeaturedTexture = new Bitmap(path);
        }
        catch (Exception exception)
        {
            Log.Debug(exception, "Could not load the featured Locker UI texture {TexturePath}", path);
        }
    }

    private void ResetManifestState()
    {
        IsCompiled = false;
        CompiledAssetCount = 0;
        CompiledTextureCount = 0;
        CataloguedWidgetCount = 0;
        GameVersion = string.Empty;
        FeaturedTexture?.Dispose();
        FeaturedTexture = null;
        OnPropertyChanged(nameof(ResourceSummary));
    }

    private string GetOutputPath(string relativePath)
        => Path.Combine(OutputDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));

    private static bool IsRelevantUiAsset(FPartialAssetData asset)
        => IsRelevantUiPath(GetSearchPath(asset));

    private static bool IsRelevantUiPath(string path)
        => path.Contains("/UI/", StringComparison.OrdinalIgnoreCase)
           || path.Contains("/Frontend/", StringComparison.OrdinalIgnoreCase)
           || path.Contains("Locker", StringComparison.OrdinalIgnoreCase)
           || path.Contains("Lobby", StringComparison.OrdinalIgnoreCase)
           || path.Contains("Cosmetic", StringComparison.OrdinalIgnoreCase)
           || path.Contains("Loadout", StringComparison.OrdinalIgnoreCase)
           || path.Contains("Emote", StringComparison.OrdinalIgnoreCase);

    private static bool IsWidgetBlueprintClass(string assetClass)
        => assetClass.Contains("WidgetBlueprint", StringComparison.OrdinalIgnoreCase)
           || assetClass.Equals("UserWidget", StringComparison.OrdinalIgnoreCase);

    private static int GetPriority(string path)
    {
        if (path.Contains("Locker", StringComparison.OrdinalIgnoreCase)) return 0;
        if (path.Contains("Loadout", StringComparison.OrdinalIgnoreCase)) return 1;
        if (path.Contains("Frontend", StringComparison.OrdinalIgnoreCase)) return 2;
        if (path.Contains("/UI/", StringComparison.OrdinalIgnoreCase)) return 3;
        if (path.Contains("Lobby", StringComparison.OrdinalIgnoreCase)) return 4;
        if (path.Contains("Cosmetic", StringComparison.OrdinalIgnoreCase)) return 5;
        return 6;
    }

    private static string GetSearchPath(FPartialAssetData asset)
        => $"{asset.PackageName.Text}/{asset.AssetName.Text}";

    private static string GetTextureCategory(string path)
    {
        if (path.Contains("Background", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Backdrop", StringComparison.OrdinalIgnoreCase))
            return "Background";
        if (path.Contains("Locker", StringComparison.OrdinalIgnoreCase)) return "Locker";
        if (path.Contains("Button", StringComparison.OrdinalIgnoreCase)
            || path.Contains("Tab", StringComparison.OrdinalIgnoreCase))
            return "Controls";
        if (path.Contains("Icon", StringComparison.OrdinalIgnoreCase)) return "Icons";
        if (path.Contains("Emote", StringComparison.OrdinalIgnoreCase)) return "Emotes";
        if (path.Contains("Character", StringComparison.OrdinalIgnoreCase)) return "Characters";
        return "Frontend";
    }

    private static string GetWidgetCategory(string path)
    {
        if (path.Contains("Locker", StringComparison.OrdinalIgnoreCase)) return "Locker";
        if (path.Contains("Loadout", StringComparison.OrdinalIgnoreCase)) return "Loadout";
        if (path.Contains("Emote", StringComparison.OrdinalIgnoreCase)) return "Emotes";
        if (path.Contains("Lobby", StringComparison.OrdinalIgnoreCase)) return "Lobby";
        if (path.Contains("Frontend", StringComparison.OrdinalIgnoreCase)) return "Frontend";
        return "Other";
    }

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
        public int SchemaVersion { get; set; }
        public string CompilerVersion { get; set; } = string.Empty;
        public DateTimeOffset CreatedUtc { get; set; }
        public string GameVersion { get; set; } = string.Empty;
        public List<LockerUiTextureEntry> Assets { get; set; } = [];
        public List<LockerUiWidgetEntry> Widgets { get; set; } = [];
    }

    private sealed class LockerUiTextureEntry
    {
        public string Name { get; set; } = string.Empty;
        public string PackagePath { get; set; } = string.Empty;
        public string ObjectPath { get; set; } = string.Empty;
        public string RelativePath { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public int Width { get; set; }
        public int Height { get; set; }
    }

    private sealed class LockerUiWidgetEntry
    {
        public string Name { get; set; } = string.Empty;
        public string PackagePath { get; set; } = string.Empty;
        public string ObjectPath { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string RootWidgetType { get; set; } = string.Empty;
        public int WidgetCount { get; set; }
        public List<string> WidgetTypes { get; set; } = [];
    }
}
