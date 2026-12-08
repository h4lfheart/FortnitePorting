using System.Collections.Generic;
using Avalonia.Controls;
using FortnitePorting.Models.CommandPalette;
using FortnitePorting.Services;
using FortnitePorting.Views;
using Material.Icons;

namespace FortnitePorting.Models.CommandPalette.Sources;

public class NavigateCommandSource(
    NavigationService navigation,
    CUE4ParseService ueParse,
    SupabaseService supabase) : ICommandSource
{
    public IEnumerable<CommandPaletteEntry> GetCommands(string query)
    {
        yield return Page<HomeView>("Home", MaterialIconKind.Home);
        yield return Page<AssetsView>("Assets", MaterialIconKind.File, requiresProvider: true);
        yield return Page<FilesView>("Files", MaterialIconKind.Folder, requiresProvider: true);
        yield return Page<MapView>("Maps", MaterialIconKind.Map, requiresProvider: true);
        yield return Page<MusicView>("Music", MaterialIconKind.Music, requiresProvider: true);
        yield return Page<PluginView>("Plugins", MaterialIconKind.Plug);
        yield return Page<ExportSettingsView>("Export Config", MaterialIconKind.FileCog);
        yield return Page<ChatView>("Chat", MaterialIconKind.Message, requiresLogin: true);
        yield return Page<LeaderboardView>("Leaderboard", MaterialIconKind.Trophy, requiresLogin: true);
    }

    private CommandPaletteEntry Page<TView>(
        string title,
        MaterialIconKind icon,
        bool requiresProvider = false,
        bool requiresLogin = false) where TView : Control
    {
        var enabled = (!requiresProvider || ueParse.FinishedLoading)
                      && (!requiresLogin || supabase.IsLoggedIn);

        return new CommandPaletteEntry
        {
            Title = title,
            Group = ECommandGroup.Navigate,
            Icon = icon,
            IsEnabled = enabled,
            Execute = () => navigation.CreateBuilder<TView>().Open()
        };
    }
}
