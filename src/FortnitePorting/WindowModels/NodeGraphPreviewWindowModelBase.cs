using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse.Utils;
using FortnitePorting.Extensions;
using FortnitePorting.Framework;
using FortnitePorting.Models.Nodes;
using FortnitePorting.Services;
using FortnitePorting.ViewModels;
using FortnitePorting.Views;

namespace FortnitePorting.WindowModels;

public abstract partial class NodeGraphPreviewWindowModelBase<TTree>(SettingsService settings) : WindowModelBase
    where TTree : NodeTree, new()
{
    [ObservableProperty] private SettingsService _settings = settings;

    [ObservableProperty] private ObservableCollection<TTree> _trees = [];
    [ObservableProperty] private TTree? _selectedTree;

    [ObservableProperty] private uint _gridSpacing = 25;

    [ObservableProperty] private Brush _backgroundBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops =
        [
            new GradientStop(Color.Parse("#9D111111"), 0),
            new GradientStop(Color.Parse("#82212121"), 1),
        ]
    };

    [RelayCommand]
    public async Task Preview(FPackageIndex index)
    {
        var asset = await index.LoadOrDefaultAsync<UObject>();
        if (asset is null) return;

        await FilesVM.PreviewAsset(asset);
    }

    [RelayCommand]
    public async Task NavigateTo(FPackageIndex index)
    {
        var asset = await index.LoadOrDefaultAsync<UObject>();
        if (asset is null) return;

        var assetPath = UEParse.Provider.FixPath(UEParse.Provider.FixPath(asset.GetPathName().SubstringBefore(".")));
        Navigation.CreateBuilder<FilesView>()
            .OnReady<FilesViewModel>(files =>
            {
                files.JumpTo(assetPath);
                AppWM.Window.BringToTop();
            })
            .Open();
    }

    [RelayCommand]
    public async Task NavigateToPath(FSoftObjectPath path)
    {
        var asset = await path.LoadOrDefaultAsync<UObject>();
        if (asset is null) return;

        var assetPath = UEParse.Provider.FixPath(UEParse.Provider.FixPath(asset.GetPathName().SubstringBefore(".")));
        Navigation.CreateBuilder<FilesView>()
            .OnReady<FilesViewModel>(files =>
            {
                files.JumpTo(assetPath);
                AppWM.Window.BringToTop();
            })
            .Open();
    }

    public void Load(UObject obj)
    {
        if (Trees.FirstOrDefault(data => data.Asset?.Equals(obj) ?? false) is { } existingData)
        {
            SelectedTree = existingData;
        }
        else
        {
            var data = new TTree();
            data.Load(obj);
            Trees.Add(data);
            SelectedTree = data;
        }
    }

    public void Load(TTree nodeTree)
    {
        if (Trees.FirstOrDefault(tree => tree.TreeName.Equals(nodeTree.TreeName)) is { } existingTree)
        {
            SelectedTree = existingTree;
        }
        else
        {
            Trees.Add(nodeTree);
            SelectedTree = nodeTree;
        }
    }
}
