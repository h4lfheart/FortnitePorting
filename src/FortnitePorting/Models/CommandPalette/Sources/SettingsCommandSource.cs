using System.Collections.Generic;
using Avalonia.Controls;
using FortnitePorting.Models.CommandPalette;
using FortnitePorting.Services;
using FortnitePorting.Views;
using FortnitePorting.Views.Settings;
using Material.Icons;

namespace FortnitePorting.Models.CommandPalette.Sources;

public class SettingsCommandSource(NavigationService navigation) : ICommandSource
{
    public IEnumerable<CommandPaletteEntry> GetCommands(string query)
    {
        yield return Page<ApplicationSettingsView>("Application", MaterialIconKind.ApplicationCog);
        yield return Page<InstallationSettingsView>("Installation", MaterialIconKind.Folder);
        yield return Page<AccountSettingsView>("Account", MaterialIconKind.Account);
        yield return Page<DeveloperSettingsView>("Developer", MaterialIconKind.Bug);
        yield return Page<McpSettingsView>("MCP", MaterialIconKind.Robot);
        yield return Page<ConsoleView>("Console", MaterialIconKind.Console);
    }

    private CommandPaletteEntry Page<TView>(string title, MaterialIconKind icon) where TView : Control
    {
        return new CommandPaletteEntry
        {
            Title = title,
            Group = ECommandGroup.Settings,
            Icon = icon,
            Execute = () => navigation.CreateBuilder<TView>().Open()
        };
    }
}
