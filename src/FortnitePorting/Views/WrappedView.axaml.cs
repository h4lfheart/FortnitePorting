using Avalonia.Input;
using FortnitePorting.Framework;
using FortnitePorting.ViewModels;

namespace FortnitePorting.Views;

public partial class WrappedView : ViewBase<WrappedViewModel>
{
    public WrappedView()
    {
        InitializeComponent();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Right or Key.Space)
        {
            ViewModel.NextSlide();
            e.Handled = true;
        }
        else if (e.Key is Key.Left)
        {
            ViewModel.PreviousSlide();
            e.Handled = true;
        }
    }
}
