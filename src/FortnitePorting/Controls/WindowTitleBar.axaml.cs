using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace FortnitePorting.Controls;

public partial class WindowTitleBar : UserControl
{
    [GeneratedStyledProperty]
    public partial string? Title { get; set; }

    [GeneratedStyledProperty(DefaultValue = true)]
    public partial bool ShowMaximize { get; set; }

    public WindowTitleBar()
    {
        InitializeComponent();
    }

    private Window? HostWindow => TopLevel.GetTopLevel(this) as Window;

    private void OnPointerPressedUpperBar(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (e.ClickCount == 2 && ShowMaximize && HostWindow is { } window)
        {
            window.WindowState = window.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
            return;
        }

        HostWindow?.BeginMoveDrag(e);
    }

    private void OnMinimizePressed(object? sender, PointerPressedEventArgs e)
    {
        HostWindow?.WindowState = WindowState.Minimized;
        e.Handled = true;
    }

    private void OnMaximizePressed(object? sender, PointerPressedEventArgs e)
    {
        HostWindow?.WindowState = HostWindow.WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
        e.Handled = true;
    }

    private void OnClosePressed(object? sender, PointerPressedEventArgs e)
    {
        HostWindow?.Close();
        e.Handled = true;
    }
}
