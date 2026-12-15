using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http.Headers;
using CUE4Parse.Encryption.Aes;
using CUE4Parse.FileProvider.Vfs;
using CUE4Parse.MappingsProvider.Usmap;
using CUE4Parse.UE4.AssetRegistry;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.IO;
using CUE4Parse.UE4.Objects.Core.Misc;
using CUE4Parse.UE4.Readers;
using CUE4Parse.UE4.Versions;
using CUE4Parse.Utils;
using FortnitePorting.Models.API.Responses;
using FortnitePorting.Shared.Extensions;
using Serilog;
using UE4Config.Parsing;

namespace FortnitePorting.Models.CUE4Parse;

public class HybridFileProvider : AbstractVfsFileProvider
{
    public const EGame LATEST_GAME_VERSION = EGame.GAME_UE6_0;

    public bool LoadExtraDirectories;
    public bool LoadOnDemandTocs;
    public event Action<string>? StatusChanged;
    private readonly DirectoryInfo WorkingDirectory;
    private readonly IEnumerable<DirectoryInfo> ExtraDirectories;
    private const SearchOption SearchOption = System.IO.SearchOption.AllDirectories;
    
    private static readonly EnumerationOptions EnumerationOptions = new()
    {
        RecurseSubdirectories = SearchOption == SearchOption.AllDirectories,
        IgnoreInaccessible = true,
    };

    private static readonly List<DirectoryInfo> InstalledBundleDirectories = 
    [
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FortniteGame", "Saved", "PersistentDownloadDir", "GameCustom", "InstalledBundles"))
    ];

    public HybridFileProvider(VersionContainer? version = null)  : base(version, StringComparer.OrdinalIgnoreCase)
    {
        SkipReferencedTextures = true;
    }

    public HybridFileProvider(string directory, List<DirectoryInfo>? extraDirectories = null, VersionContainer? version = null) : this(version)
    {
        WorkingDirectory = new DirectoryInfo(directory);
        ExtraDirectories = extraDirectories?.Where(dir => dir.Exists) ?? [];
        SkipReferencedTextures = true;
    }

    public static HybridFileProvider Create(EFortniteVersion fortniteVersion, string archiveDirectory, EGame unrealVersion) => fortniteVersion switch
    {
        EFortniteVersion.LatestOnDemand => new HybridFileProvider(new VersionContainer(LATEST_GAME_VERSION)),
        EFortniteVersion.LatestInstalled => new HybridFileProvider(archiveDirectory, InstalledBundleDirectories, new VersionContainer(LATEST_GAME_VERSION)),
        _ => new HybridFileProvider(archiveDirectory, [], new VersionContainer(unrealVersion)),
    };

    public static IoStoreOnDemandOptions CreateOnDemandOptions(DirectoryInfo cacheFolder, string? epicToken, TimeSpan timeout) => new()
    {
        ChunkHostUri = new Uri("https://egdownload.fastly-edge.com/", UriKind.Absolute),
        ChunkCacheDirectory = cacheFolder,
        Authorization = new AuthenticationHeaderValue("Bearer", epicToken),
        Timeout = timeout
    };

    public override void Initialize()
    {
        InitializeAsync().GetAwaiter().GetResult();
    }

    public async Task InitializeAsync()
    {
        if (!WorkingDirectory.Exists) 
            throw new DirectoryNotFoundException($"Provided installation folder does not exist: {WorkingDirectory.FullName}");
        
        await RegisterFiles(WorkingDirectory);
        
        if (LoadExtraDirectories)
        {
            foreach (var extraDirectory in ExtraDirectories)
            {
                await RegisterFiles(extraDirectory);
            }
        }
    }

    private static FileStream OpenShared(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    public async Task RegisterFiles(DirectoryInfo directory)
    {
        foreach (var file in directory.EnumerateFiles("*.*", EnumerationOptions))
        {
            StatusChanged?.Invoke($"Registering {file.Name}");
            
            var extension = file.Extension.SubstringAfter('.').ToLower();
            if (extension is "pak" or "utoc")
            {
                RegisterVfs(file.FullName, [ OpenShared(file.FullName) ], it => new FStreamArchive(it, OpenShared(it), Versions));
            }

            if (extension is "uondemandtoc" && LoadOnDemandTocs)
            {
                var archive = new FByteArchive(file.FullName, await File.ReadAllBytesAsync(file.FullName), Versions);
                var ioChunkToc = new IoChunkToc(archive);

                await RegisterVfsAsync(ioChunkToc);
            }
        }
    }

    public static string ParseTocPath(string onDemandText)
    {
        if (string.IsNullOrEmpty(onDemandText)) return string.Empty;

        var onDemandIni = new ConfigIni();
        onDemandIni.Read(new StringReader(onDemandText));
        return onDemandIni
            .Sections.FirstOrDefault(section => section.Name?.Equals("Endpoint") ?? false)?
            .Tokens.OfType<InstructionToken>().FirstOrDefault(token => token.Key.Equals("TocPath"))?
            .Value.Replace("\"", string.Empty) ?? string.Empty;
    }

    public static async Task<string> GetInstalledTocPathAsync(string archiveDirectory)
    {
        var onDemandPath = Path.Combine(archiveDirectory, @"..\..\..\Cloud\IoStoreOnDemand.ini");
        return File.Exists(onDemandPath) ? ParseTocPath(await File.ReadAllTextAsync(onDemandPath)) : string.Empty;
    }

    public async Task LoadTextureStreamingAsync(string tocPath, DirectoryInfo cacheFolder, Func<string, string, Task<FileInfo?>> downloadFile)
    {
        Log.Information("Found toc path: {tocPath}", tocPath);

        var tocName = tocPath.SubstringAfterLast("/");
        var onDemandFile = new FileInfo(Path.Combine(cacheFolder.FullName, tocName));
        if (!onDemandFile.Exists || onDemandFile.Length == 0)
        {
            await downloadFile($"https://download.epicgames.com/{tocPath}", onDemandFile.FullName);
        }
        
        await RegisterVfsAsync(new IoChunkToc(onDemandFile.FullName, Versions));
        await MountAsync();
    }

    public async Task LoadKeysAsync(EFortniteVersion fortniteVersion, FortniteVersionKeys? keys, string? mainKey, IEnumerable<string> extraKeys)
    {
        switch (fortniteVersion)
        {
            case EFortniteVersion.LatestInstalled:
            case EFortniteVersion.LatestOnDemand:
            {
                if (keys?.MainKey is null)
                {
                    await LoadLocalKeysAsync(mainKey, extraKeys);
                    break;
                }

                Log.Information("Submitting Main Key {Key}", keys.MainKey.Key);
                await SubmitKeyAsync(new FGuid(), new FAesKey(keys.MainKey.Key));
                
                foreach (var key in keys.ExtraKeys)
                {
                    Log.Information("Submitting Dynamic Key {Key} with GUID {Guid}", key.Key, key.GUID);
                    await SubmitKeyAsync(new FGuid(key.GUID), new FAesKey(key.Key));
                }

                await LoadLocalExtraKeysAsync(extraKeys);
                
                break;
            }
            default:
            {
                await LoadLocalKeysAsync(mainKey, extraKeys);
                break;
            }
        }
    }

    private async Task LoadLocalKeysAsync(string? mainKey, IEnumerable<string> extraKeys)
    {
        var mainEncryptionKey = string.IsNullOrWhiteSpace(mainKey) ? new FAesKey(new byte[32]) : new FAesKey(mainKey);
        
        Log.Information("Submitting Local Main Key {Key}", mainEncryptionKey.KeyString);
        await SubmitKeyAsync(new FGuid(), mainEncryptionKey);

        await LoadLocalExtraKeysAsync(extraKeys);
    }
    
    private async Task LoadLocalExtraKeysAsync(IEnumerable<string> extraKeys)
    {
        foreach (var vfs in UnloadedVfs.ToArray())
        {
            foreach (var extraKey in extraKeys)
            {
                if (string.IsNullOrWhiteSpace(extraKey)) continue;

                var extraEncryptionKey = new FAesKey(extraKey);
                if (!vfs.TestAesKey(extraEncryptionKey)) continue;
                        
                Log.Information("Submitting Local Extra Key {Key} with GUID {Guid} for {FileName}", extraEncryptionKey, vfs.EncryptionKeyGuid, vfs.Name);
                await SubmitKeyAsync(vfs.EncryptionKeyGuid, extraEncryptionKey);
            }
        }
    }

    public bool LoadVirtualPathsAndCulture(ELanguage gameLanguage)
    {
        LoadVirtualPaths();
        PostMount();

        return gameLanguage is ELanguage.English || TryChangeCulture(GetLanguageCode(gameLanguage));
    }

    public async Task LoadMappingsAsync(EFortniteVersion fortniteVersion, FortniteVersionMappings? mappings, string? mappingsFile, DirectoryInfo dataFolder, Func<string, string, Task<FileInfo?>> downloadFile)
    {
        var mappingsPath = fortniteVersion switch
        {
            EFortniteVersion.LatestInstalled or EFortniteVersion.LatestOnDemand => await GetEndpointMappingsAsync(mappings, dataFolder, downloadFile) ?? GetLocalMappings(dataFolder),
            _ when File.Exists(mappingsFile) => mappingsFile,
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(mappingsPath))
        {
            Log.Information("Failed to load mappings, path is empty");
            return;
        }
        
        MappingsContainer = new FileUsmapTypeMappingsProvider(mappingsPath, StringComparer.Ordinal);
        Log.Information("Loaded Mappings: {Path}", mappingsPath);
    }

    private static async Task<string?> GetEndpointMappingsAsync(FortniteVersionMappings? mappings, DirectoryInfo dataFolder, Func<string, string, Task<FileInfo?>> downloadFile)
    {
        if (mappings?.Url is null) return null;

        var mappingsFilePath = Path.Combine(dataFolder.FullName, mappings.Url.SubstringAfterLast("/"));
        if (File.Exists(mappingsFilePath) && new FileInfo(mappingsFilePath).GetFileHashMD5().Equals(mappings.Md5Hash))
            return mappingsFilePath;
            
        var createdFile = await downloadFile(mappings.Url, mappingsFilePath);
        if (createdFile is { Exists: false}) return null;
            
        File.SetCreationTime(mappingsFilePath, DateTime.Now);

        return mappingsFilePath;
    }

    private static string? GetLocalMappings(DirectoryInfo dataFolder)
    {
        var usmapFiles = dataFolder.GetFiles("*.usmap");
        if (usmapFiles.Length <= 0) return null;

        var latestUsmap = usmapFiles.MaxBy(x => x.CreationTime);
        return latestUsmap?.FullName;
    }

    public async Task<List<FPartialAssetData>> LoadAssetRegistriesAsync()
    {
        var assetDatas = new List<FPartialAssetData>();
        var assetRegistries = Files
            .Where(x => x.Key.Contains("AssetRegistry", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        
        foreach (var (path, file) in assetRegistries)
        {
            if (!path.EndsWith(".bin")) continue;
            if (path.Contains("Editor", StringComparison.OrdinalIgnoreCase)) continue;

            StatusChanged?.Invoke($"Loading {file.Path}");
            var assetArchive = await file.SafeCreateReaderAsync();
            if (assetArchive is null) continue;

            try
            {
                var assetRegistry = new FPartialAssetRegistryState(assetArchive);
                assetDatas.AddRange(assetRegistry.PreallocatedAssetDataBuffers);
                Log.Information("Loaded Asset Registry: {FilePath}", file.Path);
            }
            catch (Exception e)
            {
                Log.Warning("Failed to load asset registry: {FilePath}", file.Path);
                Log.Error(e.ToString());
            }
        }

        return assetDatas;
    }
}