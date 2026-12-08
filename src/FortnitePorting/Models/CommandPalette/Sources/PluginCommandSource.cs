using System.Collections.Generic;
using Avalonia.Media.Imaging;
using FortnitePorting.Extensions;
using FortnitePorting.Models.CommandPalette;
using FortnitePorting.Services;
using FortnitePorting.Views;
using Material.Icons;

namespace FortnitePorting.Models.CommandPalette.Sources;

public class PluginCommandSource(NavigationService navigation) : ICommandSource
{
    public IEnumerable<CommandPaletteEntry> GetCommands(string query)
    {
        yield return Tab(
            "Blender",
            MaterialIconKind.BlenderSoftware,
            EExportLocation.Blender,
            ImageExtensions.AvaresBitmapOrDefault("avares://FortnitePorting/Assets/Icons/Blender.png"));

        yield return Tab(
            "Unreal",
            MaterialIconKind.UnrealEngine,
            EExportLocation.Unreal,
            ImageExtensions.AvaresBitmapOrDefault("avares://FortnitePorting/Assets/Icons/Unreal.png"));
    }

    private CommandPaletteEntry Tab(
        string title,
        MaterialIconKind icon,
        EExportLocation location,
        Bitmap? iconBitmap = null)
    {
        return new CommandPaletteEntry
        {
            Title = title,
            Group = ECommandGroup.Plugins,
            Icon = icon,
            IconBitmap = iconBitmap,
            Execute = () => navigation.CreateBuilder<PluginView>()
                .Select(location)
                .Open()
        };
    }
}
