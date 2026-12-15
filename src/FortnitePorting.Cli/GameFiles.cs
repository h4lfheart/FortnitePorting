using CUE4Parse.FileProvider.Vfs;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Assets.Exports.Animation;
using CUE4Parse.UE4.Objects.Core.Math;
using FortnitePorting.CUE4Parse.Models.Fortnite.GameFeature;
using FortnitePorting.Exporting;
using FortnitePorting.Exporting.Providers;
using FortnitePorting.Models.CUE4Parse;
using Serilog;

namespace FortnitePorting.Cli;

public class GameFiles(HybridFileProvider provider, AppFolders folders) : IExportAssetProvider, IDisposable
{
    public AbstractVfsFileProvider Provider => provider;
    public List<FPartialAssetData> AssetRegistry { get; } = [];
    public List<UAnimMontage> MaleLobbyMontages { get; } = [];
    public List<UAnimMontage> FemaleLobbyMontages { get; } = [];
    public Dictionary<int, FColor> BeanstalkColors { get; } = [];
    public Dictionary<int, FLinearColor> BeanstalkMaterialProps { get; } = [];
    public Dictionary<int, FVector> BeanstalkAtlasTextureUVs { get; } = [];
    public FileInfo BinkaDecoderFile => folders.BinkaDecoder;
    public FileInfo RadaDecoderFile => folders.RadaDecoder;
    public FileInfo VgmStreamFile => folders.VgmStream;

    public static async Task<GameFiles> LoadAsync(CliSettings settings)
    {
        if (settings.FortniteVersion is EFortniteVersion.LatestOnDemand)
            throw new NotSupportedException("On-demand installations aren't supported by the CLI yet: use an installed one.");

        if (!Directory.Exists(settings.ArchiveDirectory))
            throw new DirectoryNotFoundException($"The archive directory {settings.ArchiveDirectory} does not exist: set it in Fortnite Porting's installation settings.");

        var folders = settings.Folders;
        folders.Data.Create();
        folders.Cache.Create();

        ObjectTypeRegistry.RegisterEngine(typeof(UFortGameFeatureData).Assembly);

        var files = new GameFiles(HybridFileProvider.Create(settings.FortniteVersion, settings.ArchiveDirectory, settings.UnrealVersion), folders);
        try
        {
            await files.MountAsync(settings);
            return files;
        }
        catch
        {
            files.Dispose();
            throw;
        }
    }

    private async Task MountAsync(CliSettings settings)
    {
        provider.StatusChanged += status => Log.Debug("{Status}", status);
        provider.LoadOnDemandTocs = settings.UseTextureStreaming;
        provider.LoadExtraDirectories = settings.LoadInstalledBundles;
        provider.ReadNaniteData = settings.LoadNaniteData;

        var version = settings.FortniteVersion is EFortniteVersion.LatestInstalled ? await ApiClient.FortniteVersionAsync() : null;
        Log.Information("Fortnite {Version}, archive {Path}", version?.Version ?? settings.UnrealVersion.ToString(), settings.ArchiveDirectory);

        if (settings.UseTextureStreaming)
            provider.OnDemandOptions = HybridFileProvider.CreateOnDemandOptions(folders.Cache, (await ApiClient.EpicAuthTokenAsync())?.Token, settings.RequestTimeout);

        await provider.InitializeAsync();

        if (settings.UseTextureStreaming)
        {
            try
            {
                if (await HybridFileProvider.GetInstalledTocPathAsync(settings.ArchiveDirectory) is { Length: > 0 } tocPath)
                    await provider.LoadTextureStreamingAsync(tocPath, folders.Cache);
            }
            catch (Exception e)
            {
                Log.Warning("Texture streaming failed, exporting without streamed textures: {Message}", e.Message);
            }
        }

        await provider.LoadKeysAsync(settings.FortniteVersion, version?.Keys, settings.MainKey, settings.ExtraKeys);

        if (!provider.LoadVirtualPathsAndCulture(settings.GameLanguage))
            Log.Warning("Failed to load language {Language}", settings.GameLanguage);

        await provider.LoadMappingsAsync(settings.FortniteVersion, version?.Mappings, settings.MappingsFile, folders.Data);
        await this.LoadExportAssetsAsync();
        AssetRegistry.AddRange(await provider.LoadAssetRegistriesAsync());
    }

    public void Dispose() => provider.Dispose();
}
