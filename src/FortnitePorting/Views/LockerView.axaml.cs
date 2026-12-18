using Avalonia.Controls;
using Avalonia.Interactivity;
using FortnitePorting.Framework;
using FortnitePorting.Models.Assets.Base;
using FortnitePorting.Models.Locker;
using FortnitePorting.ViewModels;

namespace FortnitePorting.Views;

public partial class LockerView : ViewBase<LockerViewModel>
{
    public LockerView()
    {
        InitializeComponent();
    }

    private async void OnCategoryPressed(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: LockerCategoryOption category })
            await ViewModel.SelectCategoryAsync(category);
    }

    private async void OnAssetPressed(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: BaseAssetItem item })
            await ViewModel.SelectAssetAsync(item);
    }
}
