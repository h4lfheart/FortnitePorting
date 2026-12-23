using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Reactive.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using FortnitePorting.Framework;
using FortnitePorting.Models.API.Responses;
using FortnitePorting.Models.Wrapped;
using ReactiveUI;

namespace FortnitePorting.ViewModels.Wrapped;

public partial class WrappedActivityViewModel : ViewModelBase
{
    private const double MaxBarHeight = 160.0;
    private const double MinBarHeight = 6.0;

    [ObservableProperty] private WrappedViewModel _wrapped;
    [ObservableProperty] private string _busiestMonthName = "-";
    [ObservableProperty] private string _peakHourText = "-";

    public ObservableCollection<WrappedMonthBar> MonthlyBars { get; } = [];

    public WrappedActivityViewModel(WrappedViewModel wrapped)
    {
        _wrapped = wrapped;

        wrapped.WhenAnyValue(x => x.Response)
            .WhereNotNull()
            .Subscribe(Apply);
    }

    private void Apply(WrappedResponse response)
    {
        BusiestMonthName = response.Time.BusiestMonth is >= 1 and <= 12
            ? CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(response.Time.BusiestMonth.Value)
            : "-";

        PeakHourText = response.Time.PeakHourUtc is { } hourUtc
            ? FormatHour(hourUtc)
            : "-";

        MonthlyBars.Clear();
        var maxAssets = response.Time.MonthlyActivity.Count > 0
            ? response.Time.MonthlyActivity.Max(m => m.AssetsExported)
            : 0;

        foreach (var entry in response.Time.MonthlyActivity.OrderBy(m => m.Month))
        {
            var monthLabel = entry.Month is >= 1 and <= 12
                ? CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(entry.Month)
                : entry.Month.ToString();

            var barHeight = maxAssets > 0 && entry.AssetsExported > 0
                ? Math.Max(MinBarHeight, (double) entry.AssetsExported / maxAssets * MaxBarHeight)
                : MinBarHeight;

            var isBusiest = response.Time.BusiestMonth == entry.Month && entry.AssetsExported > 0;
            MonthlyBars.Add(new WrappedMonthBar(monthLabel, entry.AssetsExported, barHeight, isBusiest));
        }
    }

    private static string FormatHour(int hourUtc) =>
        DateTime.UtcNow.Date
            .AddHours(hourUtc)
            .ToLocalTime()
            .ToString("h tt", CultureInfo.CurrentCulture);
}
