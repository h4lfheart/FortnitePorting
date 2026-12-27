using Avalonia;
using Avalonia.Controls;

namespace FortnitePorting.Controls.Leaderboard;

public partial class LeaderboardRankBadge : UserControl
{
    [GeneratedStyledProperty]
    public partial int Ranking { get; set; }

    public LeaderboardRankBadge()
    {
        InitializeComponent();
    }
}
