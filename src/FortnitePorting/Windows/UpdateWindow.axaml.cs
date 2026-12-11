using Avalonia.Controls;
using Avalonia.Input;
using FortnitePorting.Framework;
using FortnitePorting.Services;
using FortnitePorting.WindowModels;

namespace FortnitePorting.Windows;

public partial class UpdateWindow : WindowBase<UpdateWindowModel>
{
    public UpdateWindow() : base(initializeWindowModel: false)
    {
        InitializeComponent();
        DataContext = WindowModel;
        TaskService.Run(WindowModel.Initialize);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        WindowModel.NotifyClosing();
        base.OnClosing(e);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }
}
