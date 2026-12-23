using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FortnitePorting.Framework;
using FortnitePorting.Services;

namespace FortnitePorting.ViewModels.Wrapped;

public partial class WrappedIntroViewModel(WrappedViewModel wrapped, SupabaseService supabase) : ViewModelBase
{
    [ObservableProperty] private WrappedViewModel _wrapped = wrapped;
    [ObservableProperty] private SupabaseService _supaBase = supabase;

    [RelayCommand]
    public void NextSlide() => Wrapped.NextSlide();
}
