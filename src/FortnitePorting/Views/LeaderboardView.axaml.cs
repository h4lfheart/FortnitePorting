using FortnitePorting.Controls.Navigation.Sidebar;
using FortnitePorting.Framework;
using FortnitePorting.ViewModels;
using FortnitePorting.Views.Leaderboard;

namespace FortnitePorting.Views;

public partial class LeaderboardView : ViewBase<LeaderboardViewModel>
{
    public LeaderboardView()
    {
        InitializeComponent();

        Navigation.Leaderboard.Initialize(Sidebar, ContentFrame);
        Navigation.Leaderboard.OpenInitial<LeaderboardPersonalView>();
    }

    private void OnItemSelected(object? sender, SidebarItemSelectedArgs e)
    {
        Navigation.Leaderboard.Open(e.Tag);
    }
}
