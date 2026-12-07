using Avalonia.Controls;
using Avalonia.Interactivity;
using FortnitePorting.Application;
using FortnitePorting.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FortnitePorting.Framework;

public abstract class ViewBase<T> : UserControl where T : ViewModelBase
{
    protected readonly T ViewModel;

    public ViewBase(T? templateViewModel = null)
    {
        ViewModel = templateViewModel ?? AppServices.Services.GetRequiredService<T>();
        DataContext = ViewModel;
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);

        if (!ViewModel.IsInitialized)
        {
            ViewModel.IsInitialized = true;
            TaskService.Run(async () =>
            {
                await ViewModel.Initialize();
                await TaskService.RunDispatcherAsync(FinishOpen);
            });
            return;
        }

        TaskService.RunDispatcher(FinishOpen);
    }

    private void FinishOpen()
    {
        Navigation.NotifyViewReady(GetType());
        TaskService.RunDispatcher(ViewModel.OnViewOpened);
    }

    protected override async void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        
        await ViewModel.OnViewExited();
    }
}
