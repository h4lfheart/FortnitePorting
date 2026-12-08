using System;
using System.Collections.Generic;
using System.IO;
using FortnitePorting.Models.CommandPalette;
using FortnitePorting.Services;
using FortnitePorting.ViewModels;
using FortnitePorting.ViewModels.Settings;
using Material.Icons;

namespace FortnitePorting.Models.CommandPalette.Sources;

public class UtilityCommandSource(
    AppService app,
    InfoService info,
    SettingsViewModel settings,
    InstallationSettingsViewModel installation) : ICommandSource
{
    public IEnumerable<CommandPaletteEntry> GetCommands(string query)
    {
        yield return Action(
            "Open App Data Folder",
            MaterialIconKind.FolderOpen,
            () => app.Launch(app.ApplicationDataFolder.FullName));

        yield return Action(
            "Open Assets Folder",
            MaterialIconKind.Folder,
            () => app.Launch(app.AssetsFolder.FullName));
        
        yield return Action(
            "Open Logs Folder",
            MaterialIconKind.FolderText,
            () => app.LaunchSelected(info.LogFilePath));

        yield return Action(
            "Open Log File",
            MaterialIconKind.FileDocument,
            () => app.Launch(info.LogFilePath));

        yield return Action(
            "Open Documentation",
            MaterialIconKind.BookOpenPageVariant,
            () => app.Launch(Globals.DOCS_URL));

    }

    private static CommandPaletteEntry Action(
        string title,
        MaterialIconKind icon,
        Action execute,
        string? subtitle = null,
        bool enabled = true)
    {
        return new CommandPaletteEntry
        {
            Title = title,
            Subtitle = subtitle,
            Group = ECommandGroup.Utilities,
            Icon = icon,
            IsEnabled = enabled,
            Execute = execute
        };
    }
}
