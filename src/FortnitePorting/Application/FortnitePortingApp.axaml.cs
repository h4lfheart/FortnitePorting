using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using FluentAvalonia.Styling;
using FortnitePorting.Shared.Extensions;

namespace FortnitePorting.Application;

public partial class FortnitePortingApp : Avalonia.Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);

        if (Styles.OfType<FluentAvaloniaTheme>().FirstOrDefault() is { } fluentTheme
            && TryGetResource("FPAccentColor", ActualThemeVariant, out var accent)
            && accent is Color accentColor)
        {
            fluentTheme.CustomAccentColor = accentColor;
        }
        
        AppServices.Initialize();
        
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            App.InitializeDesktop(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }
    
}