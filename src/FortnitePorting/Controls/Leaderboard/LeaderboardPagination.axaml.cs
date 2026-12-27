using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace FortnitePorting.Controls.Leaderboard;

public partial class LeaderboardPagination : UserControl
{
    [GeneratedStyledProperty]
    public partial string? PageInfo { get; set; }

    [GeneratedStyledProperty]
    public partial ICommand? PreviousPageCommand { get; set; }

    [GeneratedStyledProperty]
    public partial ICommand? NextPageCommand { get; set; }

    public LeaderboardPagination()
    {
        InitializeComponent();
    }
}
