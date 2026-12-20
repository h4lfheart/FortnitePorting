using Avalonia.Controls;
using FortnitePorting.Controls.Navigation.Sidebar;

namespace FortnitePorting.Framework;

public abstract class SettingsSectionViewBase<T> : ViewBase<T> where T : ViewModelBase
{
    protected SettingsSectionViewBase(T? templateViewModel = null) : base(templateViewModel)
    {
    }

    protected void ApplySidebarSection(ContentControl sectionContent, SidebarItemSelectedArgs e)
    {
        if (e.Tag is not Control control) return;

        sectionContent.Content = control;
    }
}
