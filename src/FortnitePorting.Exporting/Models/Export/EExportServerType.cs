using System.ComponentModel;

namespace FortnitePorting.Services;

public enum EExportServerType
{
    None = -1,

    [Description("Blender")]
    Blender = 40000,

    [Description("Unreal Engine")]
    Unreal = 40001
}

public static class EExportServerTypeExtensions
{
    extension(EExportLocation exportLocation)
    {
        public EExportServerType ServerType => exportLocation switch
        {
            EExportLocation.Blender => EExportServerType.Blender,
            EExportLocation.Unreal => EExportServerType.Unreal,
            _ => EExportServerType.None
        };
    }

    extension(EExportServerType serverType)
    {
        public EExportLocation LocationType => serverType switch
        {
            EExportServerType.Blender => EExportLocation.Blender,
            EExportServerType.Unreal => EExportLocation.Unreal,
            _ => EExportLocation.AssetsFolder
        };
    }
}
