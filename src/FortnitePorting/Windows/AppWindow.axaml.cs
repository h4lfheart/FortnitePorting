using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using FortnitePorting.Application;
using FortnitePorting.Controls.Navigation.Sidebar;
using FortnitePorting.Framework;
using FortnitePorting.Services;
using FortnitePorting.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using AppWindowModel = FortnitePorting.WindowModels.AppWindowModel;

namespace FortnitePorting.Windows;

public partial class AppWindow : WindowBase<AppWindowModel>
{
    private readonly CommandPaletteViewModel _commandPalette;

    public AppWindow() : base(initializeWindowModel: false)
    {
        _commandPalette = AppServices.Services.GetRequiredService<CommandPaletteViewModel>();

        InitializeComponent();
        DataContext = WindowModel;
        
        Navigation.App.Initialize(Sidebar, ContentFrame);
        
        KeyDownEvent.AddClassHandler<TopLevel>((sender, args) => BlackHole.HandleKey(args.Key), handledEventsToo: true);
        AddHandler(KeyDownEvent, OnGlobalKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);

        WindowModel.SupaBase.LevelUp += (sender, level) =>
        {
            TaskService.RunDispatcher(async () => await LevelUpOverlay.ShowLevelUp(level));
        };
    }

    private void OnGlobalKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is not { Key: Key.K, KeyModifiers: KeyModifiers.Control })
            return;

        if (!AppSettings.Installation.FinishedSetup)
            return;

        _commandPalette.Toggle();
        e.Handled = true;
    }

    private void OnSidebarItemSelected(object? sender, SidebarItemSelectedArgs args)
    {
        if (!AppSettings.Installation.FinishedSetup) return;

        Navigation.App.Open(args.Tag);
    }

    private void OnHelpPressed(object? sender, EventArgs e)
    {
        App.Launch(Globals.DOCS_URL);
    }

    private void OnCommandPaletteClick(object? sender, PointerPressedEventArgs e)
    {
        _commandPalette.Open();
        e.Handled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        App.Lifetime.Shutdown();
    }
}