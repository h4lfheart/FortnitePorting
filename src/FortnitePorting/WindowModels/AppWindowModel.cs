using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FortnitePorting.Framework;
using FortnitePorting.Models.API.Responses;
using FortnitePorting.Models.Information;
using FortnitePorting.Services;
using FortnitePorting.Views;

namespace FortnitePorting.WindowModels;

public partial class AppWindowModel(
    InfoService info,
    SettingsService settings,
    SupabaseService supabase,
    CUE4ParseService ueParse,
    BlackHoleService blackHole,
    ChatService chat,
    APIService api) : WindowModelBase
{
    [ObservableProperty] private InfoService _info = info;
    [ObservableProperty] private SettingsService _settings = settings;
    [ObservableProperty] private SupabaseService _supaBase = supabase;
    [ObservableProperty] private CUE4ParseService _UEParse = ueParse;
    [ObservableProperty] private BlackHoleService _blackHole = blackHole;
    [ObservableProperty] private ChatService _chat = chat;

    private readonly APIService _api = api;

    [ObservableProperty] private int _chatNotifications;
    [ObservableProperty] private SetupView? _setupViewContent;
    [ObservableProperty] private SettingsView? _settingsViewContent;
    [ObservableProperty] private bool _isSettingsOpen;
    [ObservableProperty] private BroadcastResponse[] _broadcasts = [];

    public override async Task Initialize()
    {
        if (!Settings.Installation.FinishedSetup)
        {
            await TaskService.RunDispatcherAsync(() =>
            {
                SetupViewContent = new SetupView();
            });
        }

        var broadcastResponse = await _api.FortnitePorting.Broadcasts();
        foreach (var broadcast in broadcastResponse.Entries)
        {
            var satisfiesMaxVersion = broadcast.MaxVersion is null || Globals.Version <= broadcast.MaxVersion;
            var satisfiesMinVersion = broadcast.MinVersion is null || Globals.Version >= broadcast.MinVersion;
            var hasValidVisibility = broadcast.Permanent || Settings.Application.DiscoveredBroadcastIds.Add(broadcast.Id);

            if (satisfiesMaxVersion && satisfiesMinVersion && hasValidVisibility)
                Info.Broadcast(broadcast);
        }
    }

    [RelayCommand]
    public void OpenSettings()
    {
        TaskService.RunDispatcher(() =>
        {
            SettingsViewContent ??= new SettingsView();
            IsSettingsOpen = true;
        });
    }

    [RelayCommand]
    public void CloseSettings()
    {
        TaskService.RunDispatcher(() => IsSettingsOpen = false);
    }
}