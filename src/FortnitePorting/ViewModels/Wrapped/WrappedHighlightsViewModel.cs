using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reactive.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using FortnitePorting.Framework;
using FortnitePorting.Models.API.Responses;
using FortnitePorting.Models.Wrapped;
using Material.Icons;
using ReactiveUI;

namespace FortnitePorting.ViewModels.Wrapped;

public partial class WrappedHighlightsViewModel : ViewModelBase
{
    [ObservableProperty] private string _firstExportText = "-";
    [ObservableProperty] private string _lastExportText = "-";
    [ObservableProperty] private IReadOnlyList<WrappedHighlightItem> _stats = [];

    public WrappedHighlightsViewModel(WrappedViewModel wrapped)
    {
        wrapped.WhenAnyValue(x => x.Response)
            .WhereNotNull()
            .Subscribe(Apply);
    }

    private void Apply(WrappedResponse response)
    {
        FirstExportText = response.Time.FirstExportAt is { } first
            ? first.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture)
            : "-";

        LastExportText = response.Time.LastExportAt is { } last
            ? last.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture)
            : "-";

        Stats =
        [
            new WrappedHighlightItem
            (
                MaterialIconKind.PackageVariantClosed,
                "Assets Exported",
                response.Volume.TotalAssetsExported,
                Color.Parse("#C084FC"),
                Color.Parse("#953BF8")
            ),
            new WrappedHighlightItem
            (
                MaterialIconKind.LayersOutline,
                "Total Exports",
                response.Volume.TotalExportBatches,
                Color.Parse("#60A5FA"),
                Color.Parse("#3B82F6")
            ),
            new WrappedHighlightItem
            (
                MaterialIconKind.StarFourPointsOutline,
                "Unique Assets",
                response.Volume.UniqueAssetsExported,
                Color.Parse("#F472B6"),
                Color.Parse("#DB2777")
            ),
            new WrappedHighlightItem
            (
                MaterialIconKind.CalendarCheckOutline,
                "Active Days",
                response.Volume.ActiveDays,
                Color.Parse("#FFD452"),
                Color.Parse("#FF7B2E")
            ),
            new WrappedHighlightItem
            (
                MaterialIconKind.Login,
                "Total Logins",
                response.Volume.TotalLogins,
                Color.Parse("#6CFF73"),
                Color.Parse("#20B954")
            ),
            new WrappedHighlightItem
            (
                MaterialIconKind.AlertCircleOutline,
                "Errors Survived",
                response.TotalErrors,
                Color.Parse("#FF8A8A"),
                Color.Parse("#E04F4F")
            ),
        ];
    }
}
