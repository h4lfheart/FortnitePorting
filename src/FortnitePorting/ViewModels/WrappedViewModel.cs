using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FortnitePorting.Framework;
using FortnitePorting.Models.API.Responses;
using FortnitePorting.Services;
using Serilog;

namespace FortnitePorting.ViewModels;

public enum WrappedState
{
    Loading,
    Ready,
    NoData,
}

public partial class WrappedViewModel(
    APIService api,
    FeatureFlagsService featureFlags) : ViewModelBase
{
    public const int TotalSlides = 5;

    [ObservableProperty] private WrappedResponse? _response;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsLoading), nameof(IsReady), nameof(IsNoData))]
    private WrappedState _state = WrappedState.Loading;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanGoBack), nameof(CanGoNext), nameof(SlideCounterText))]
    private int _currentSlide;

    public bool IsLoading => State == WrappedState.Loading;
    public bool IsReady => State == WrappedState.Ready;
    public bool IsNoData => State == WrappedState.NoData;

    public bool CanGoBack => CurrentSlide > 0;
    public bool CanGoNext => CurrentSlide < TotalSlides - 1;
    public string SlideCounterText => $"{CurrentSlide + 1} / {TotalSlides}";

    public override async Task OnViewOpened()
    {
        await LoadWrappedAsync();
    }

    [RelayCommand]
    public void NextSlide()
    {
        if (CurrentSlide < TotalSlides - 1)
            CurrentSlide++;
    }

    [RelayCommand]
    public void PreviousSlide()
    {
        if (CurrentSlide > 0)
            CurrentSlide--;
    }

    private async Task LoadWrappedAsync()
    {
        State = WrappedState.Loading;
        CurrentSlide = 0;

        try
        {
            var year = featureFlags.Get<int>("wrapped_year", DateTime.UtcNow.Year);
            var response = await api.FortnitePorting.Wrapped(year);
            if (response is null)
            {
                Response = null;
                State = WrappedState.NoData;
                return;
            }

            Response = response;
            var hasData = response.Volume.TotalExportBatches > 0 || response.Volume.TotalLogins > 0;
            State = hasData ? WrappedState.Ready : WrappedState.NoData;
        }
        catch (Exception e)
        {
            Response = null;
            State = WrappedState.NoData;
        }
    }
}
