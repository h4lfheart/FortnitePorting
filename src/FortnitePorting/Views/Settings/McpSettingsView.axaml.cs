using Avalonia.Input;
using FortnitePorting.Framework;
using FortnitePorting.Services;
using FortnitePorting.ViewModels.Settings;

namespace FortnitePorting.Views.Settings;

public partial class McpSettingsView : ViewBase<McpSettingsViewModel>
{
    public McpSettingsView() : base(AppSettings.Mcp)
    {
        InitializeComponent();
    }

    private void OnEndpointTextPressed(object? sender, PointerPressedEventArgs e)
    {
        TaskService.Run(ViewModel.CopyEndpoint);
    }
}
