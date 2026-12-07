using System;
using FortnitePorting.Controls.Navigation.Sidebar;
using FortnitePorting.Framework;
using FortnitePorting.ViewModels;

namespace FortnitePorting.Views;

public partial class PluginView : ViewBase<PluginViewModel>
{
    public PluginView() : base(AppSettings.Plugin)
    {
        InitializeComponent();

        Navigation.Plugin.Initialize(Sidebar, ContentFrame);
        Navigation.Plugin.AddTypeResolver<EExportLocation>(location =>
        {
            var name = location.ToString();
            var viewName = $"FortnitePorting.Views.Plugin.{name}PluginView";

            var type = Type.GetType(viewName);
            return type;
        });
        Navigation.Plugin.OpenInitial(EExportLocation.Blender);
    }

    private void OnItemSelected(object? sender, SidebarItemSelectedArgs e)
    {
        if (e.Tag is not EExportLocation exportLocation) return;

        Navigation.Plugin.Open(exportLocation);
    }
}