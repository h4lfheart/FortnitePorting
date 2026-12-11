using CommunityToolkit.Mvvm.ComponentModel;
using FortnitePorting.Framework;

namespace FortnitePorting.ViewModels.Settings;

public partial class DeveloperSettingsViewModel : SettingsViewModelBase
{
     [ObservableProperty] private int _chunkCacheLifetime = 7;
     [ObservableProperty] private int _requestTimeoutSeconds = 60;
}
