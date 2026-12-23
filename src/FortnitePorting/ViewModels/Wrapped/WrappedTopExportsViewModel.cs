using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using FortnitePorting.Framework;
using FortnitePorting.Models.API.Responses;
using FortnitePorting.Models.Wrapped;
using FortnitePorting.Services;
using ReactiveUI;

namespace FortnitePorting.ViewModels.Wrapped;

public partial class WrappedTopExportsViewModel : ViewModelBase
{
    private readonly AssetLoaderService _assetLoading;
    private readonly CUE4ParseService _ueParse;

    [ObservableProperty] private IReadOnlyList<WrappedTopAssetItem> _topAssetsLeft = [];
    [ObservableProperty] private IReadOnlyList<WrappedTopAssetItem> _topAssetsRight = [];

    public WrappedTopExportsViewModel(WrappedViewModel wrapped, AssetLoaderService assetLoading, CUE4ParseService ueParse)
    {
        _assetLoading = assetLoading;
        _ueParse = ueParse;

        wrapped.WhenAnyValue(x => x.Response)
            .WhereNotNull()
            .Subscribe(response => TaskService.Run(() => LoadAsync(response)));
    }

    private async Task LoadAsync(WrappedResponse response)
    {
        var items = response.TopAssets
            .Take(10)
            .Select((asset, index) => new WrappedTopAssetItem(index + 1, asset.Path, asset.Count))
            .ToList();

        TopAssetsLeft = [..items.Take(5)];
        TopAssetsRight = [..items.Skip(5).Take(5)];

        await Task.WhenAll(items.Select(item => item.LoadAsync(_assetLoading, _ueParse)));
    }
}
