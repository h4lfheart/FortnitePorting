using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using FortnitePorting.Application;
using FortnitePorting.Models.CommandPalette;
using FortnitePorting.Services;
using FortnitePorting.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;

namespace FortnitePorting.Controls;

public partial class CommandPalette : UserControl
{
    private readonly CommandPaletteViewModel _viewModel;

    public CommandPalette()
    {
        _viewModel = AppServices.Services.GetRequiredService<CommandPaletteViewModel>();
        InitializeComponent();
        DataContext = _viewModel;

        _viewModel.WhenAnyValue(x => x.IsOpen)
            .Where(open => open)
            .Subscribe(_ => TaskService.PostDispatcher(SearchBar.FocusQuery));

        _viewModel.WhenAnyValue(x => x.Selected)
            .WhereNotNull()
            .Subscribe(selected => TaskService.PostDispatcher(() => ResultsList.ScrollIntoView(selected)));

        AddHandler(KeyDownEvent, OnTunnelKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnTunnelKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_viewModel.IsOpen)
            return;

        switch (e.Key)
        {
            case Key.Down:
                _viewModel.MoveSelection(1);
                e.Handled = true;
                break;
            case Key.Up:
                _viewModel.MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                _viewModel.ExecuteSelected();
                e.Handled = true;
                break;
            case Key.Escape:
                _viewModel.Close();
                e.Handled = true;
                break;
        }
    }

    private void OnBackdropPointerPressed(object? sender, PointerPressedEventArgs e) => _viewModel.Close();

    private void OnResultsContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is not ListBoxItem container)
            return;

        container.IsEnabled = container.DataContext is not CommandPaletteEntry entry || entry.IsEnabled;
    }

    private void OnResultsPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton is not MouseButton.Left)
            return;

        if (e.Source is not Control source)
            return;

        if (source.FindAncestorOfType<ListBoxItem>() is not { } listBoxItem)
            return;

        if (listBoxItem.DataContext is not CommandPaletteEntry { IsEnabled: true } entry)
            return;

        _viewModel.Execute(entry);
    }
}
