namespace FortnitePorting.Exporting;

public record AppFolders(DirectoryInfo Root)
{
    public static readonly FileInfo SettingsFile = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FortnitePorting", "AppSettingsV4.json"));
    public static readonly DirectoryInfo DefaultRoot = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FortnitePorting"));

    public DirectoryInfo Data => new(Path.Combine(Root.FullName, ".data"));
    public DirectoryInfo Cache => new(Path.Combine(Root.FullName, ".cache"));
    public DirectoryInfo Assets => new(Path.Combine(Root.FullName, "Assets"));
    public DirectoryInfo Plugins => new(Path.Combine(Root.FullName, "Plugins"));

    public FileInfo BinkaDecoder => new(Path.Combine(Data.FullName, "binka", "binkadec.exe"));
    public FileInfo RadaDecoder => new(Path.Combine(Data.FullName, "rada", "radadec.exe"));
    public FileInfo VgmStream => new(Path.Combine(Data.FullName, "vgmstream", "vgmstream-cli.exe"));
}
