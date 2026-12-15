using CUE4Parse.UE4.Versions;
using FortnitePorting.Exporting;
using FortnitePorting.Exporting.Models;
using Newtonsoft.Json.Linq;

namespace FortnitePorting.Cli;

public class CliSettings
{
    private readonly JObject _settings;
    private readonly JObject _profile;

    private CliSettings(JObject settings)
    {
        _settings = settings;
        var profiles = settings.SelectToken("Installation.Profiles")?.Children<JObject>().ToArray() ?? [];
        _profile = profiles.FirstOrDefault(profile => profile.Value<bool>("IsSelected"))
                   ?? profiles.FirstOrDefault()
                   ?? throw new InvalidOperationException("The settings have no installation profile: set one up in Fortnite Porting first.");
    }

    public static CliSettings Load(FileInfo file)
    {
        if (!file.Exists)
            throw new FileNotFoundException($"No settings at {file.FullName}: set up an installation in Fortnite Porting first, or pass --settings.");

        return new CliSettings(JObject.Parse(File.ReadAllText(file.FullName)));
    }

    public EFortniteVersion FortniteVersion => (EFortniteVersion) _profile.Value<int>("FortniteVersion");
    public string ArchiveDirectory => _profile.Value<string>("ArchiveDirectory") ?? string.Empty;
    public EGame UnrealVersion => (EGame) _profile.Value<long>("UnrealVersion");
    public ELanguage GameLanguage => (ELanguage) _profile.Value<int>("GameLanguage");
    public bool UseTextureStreaming => FortniteVersion is EFortniteVersion.LatestInstalled && _profile.Value<bool>("UseTextureStreaming");
    public bool LoadInstalledBundles => _profile.Value<bool>("LoadInstalledBundles");
    public bool LoadNaniteData => _profile.Value<bool>("LoadNaniteData");
    public string? MappingsFile => _profile.Value<bool>("UseMappingsFile") ? _profile.Value<string>("MappingsFile") : null;
    public string? MainKey => _profile.SelectToken("MainKey.KeyString")?.Value<string>();
    public IEnumerable<string> ExtraKeys => _profile["ExtraKeys"]?.Children<JObject>().Select(key => key.Value<string>("KeyString")).OfType<string>() ?? [];
    public TimeSpan RequestTimeout => TimeSpan.FromSeconds(_settings.SelectToken("Developer.RequestTimeoutSeconds")?.Value<int>() ?? 60);

    public AppFolders Folders => new(Application("UseAppDataPath", "AppDataPath") ?? AppFolders.DefaultRoot);
    public string AssetsRoot => (Application("UseAssetsPath", "AssetsPath") ?? Folders.Assets).FullName;

    public JObject PluginSettings(EExportLocation location) => _settings.SelectToken($"ExportSettings.{SettingsName(location)}") as JObject
        ?? throw new InvalidOperationException($"The settings have no {SettingsName(location)} export settings: open them once in Fortnite Porting.");

    public ExportSettings CreateExportSettings(EExportLocation location) => PluginSettings(location).ToObject<ExportSettings>() ?? new ExportSettings();

    private DirectoryInfo? Application(string useName, string pathName)
    {
        var path = _settings.SelectToken($"Application.{pathName}")?.Value<string>();
        return _settings.SelectToken($"Application.{useName}")?.Value<bool>() is true && Directory.Exists(path) ? new DirectoryInfo(path) : null;
    }

    private static string SettingsName(EExportLocation location) => location switch
    {
        EExportLocation.Blender => "Blender",
        EExportLocation.Unreal => "Unreal",
        _ => "Folder"
    };
}
