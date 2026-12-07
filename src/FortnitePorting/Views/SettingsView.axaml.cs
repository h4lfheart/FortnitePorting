using FortnitePorting.Controls.Navigation.Sidebar;
using FortnitePorting.Framework;
using FortnitePorting.ViewModels;
using FortnitePorting.Views.Settings;

namespace FortnitePorting.Views;

public partial class SettingsView : ViewBase<SettingsViewModel>
{
    public SettingsView()
    {
        InitializeComponent();

        Navigation.Settings.Initialize(Sidebar, ContentFrame);
        Navigation.Settings.OpenInitial<ApplicationSettingsView>();
    }

    private void OnItemSelected(object? sender, SidebarItemSelectedArgs e)
    {
        Navigation.Settings.Open(e.Tag);
    }
}