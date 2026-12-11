using System;
using System.Reactive.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ReactiveUI;

namespace FortnitePorting.ViewModels.Settings;

public partial class McpSettingsViewModel : SettingsViewModelBase
{
    [ObservableProperty] private bool _isEnabled;

    [ObservableProperty] private int _port = 24000;

    public string EndpointText => Mcp.IsListening
        ? Mcp.Endpoint
        : "Not Listening";

    public override async Task Initialize()
    {
        this.WhenAnyValue(vm => vm.IsEnabled, vm => vm.Port)
            .Skip(1)
            .Subscribe(_ => Mcp.Sync());

        Mcp.WhenAnyValue(service => service.IsListening, service => service.Endpoint)
            .Subscribe(_ => OnPropertyChanged(nameof(EndpointText)));
    }

    [RelayCommand]
    public async Task CopyEndpoint()
    {
        if (!Mcp.IsListening) return;

        await App.Clipboard.SetTextAsync(EndpointText);
        Info.Message("MCP", "Copied the endpoint to the clipboard!");
    }
}
