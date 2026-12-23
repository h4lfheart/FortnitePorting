using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FortnitePorting.Framework;

namespace FortnitePorting.ViewModels.Settings;

public partial class DeveloperSettingsViewModel : SettingsViewModelBase
{
    [ObservableProperty] private int _chunkCacheLifetime = 7;
    [ObservableProperty] private int _requestTimeoutSeconds = 60;
    [ObservableProperty] private ObservableCollection<KeyValuePair<string, string>> _activeFeatureFlags = [];

    public override Task Initialize()
    {
        LoadFlags();
        return Task.CompletedTask;
    }

    [RelayCommand]
    public async Task RefreshFeatureFlags()
    {
        await FeatureFlags.RefreshAsync();
        LoadFlags();
        Info.Message("Feature Flags", "Refreshed feature flags from the server.");
    }

    private void LoadFlags()
    {
        ActiveFeatureFlags = new ObservableCollection<KeyValuePair<string, string>>(
            FeatureFlags.Flags.OrderBy(kv => kv.Key)
        );
    }
}
