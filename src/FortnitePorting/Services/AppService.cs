using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using CUE4Parse.Utils;
using FluentAvalonia.UI.Controls;
using FortnitePorting.Application;
using FortnitePorting.Extensions;
using FortnitePorting.Framework;
using FortnitePorting.Models.Information;
using FortnitePorting.Models.Leaderboard;
using FortnitePorting.ViewModels;
using FortnitePorting.Views;
using FortnitePorting.Windows;
using Microsoft.Win32;
using RestSharp;
using Serilog;

namespace FortnitePorting.Services;

public class AppService(UpdateService updates) : IService
{
    public IClassicDesktopStyleApplicationLifetime Lifetime;
    public IStorageProvider StorageProvider => Lifetime.MainWindow!.StorageProvider;
    public IClipboard Clipboard => Lifetime.MainWindow!.Clipboard!;

    private readonly SemaphoreSlim _reloadSemaphore = new(1, 1);
    private string? _pendingUrl;

    public DirectoryInfo ApplicationDataFolder => AppSettings.Application.UseAppDataPath && Directory.Exists(AppSettings.Application.AppDataPath)
        ? new DirectoryInfo(AppSettings.Application.AppDataPath) 
        : new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FortnitePorting"));
    
    public DirectoryInfo DataFolder => new(Path.Combine(App.ApplicationDataFolder.FullName, ".data"));
    public DirectoryInfo AssetsFolder => new(Path.Combine(App.ApplicationDataFolder.FullName, "Assets"));
    public DirectoryInfo PluginsFolder => new(Path.Combine(App.ApplicationDataFolder.FullName, "Plugins"));
    
    private const string SCHEME_NAME = "fortniteporting";
    
    public void InitializeDesktop(IClassicDesktopStyleApplicationLifetime desktop)
    {
        Lifetime = desktop;
        Lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Lifetime.Exit += OnAppExit;
        
        Initialize();
        TaskService.Run(StartAsync);
    }

    public void Initialize()
    {
        AppSettings.Load();
        AssetLoading.SetMaxParallelIconLoads(AppSettings.Application.MaxParallelIconLoads);
        Info.CreateLogger();
        DataFolder.Create();
    }

    private async Task StartAsync()
    {
        var hasUpdate = !Globals.IsDevBuild && AppSettings.Application.AutoUpdate && await TryCheckForUpdateAsync();
        await TaskService.RunDispatcherAsync(() =>
        {
            if (hasUpdate)
                ShowUpdateWindow();
            else
                ShowMainWindow();
        });
    }

    private async Task<bool> TryCheckForUpdateAsync()
    {
        try
        {
            return await updates.CheckForUpdateAsync();
        }
        catch (Exception exception)
        {
            Log.Error(exception, "Update check failed");
            return false;
        }
    }

    public void ShowMainWindow()
    {
        if (Lifetime.MainWindow is AppWindow)
            return;

        Dependencies.Ensure();
        AssetsFolder.Create();
        PluginsFolder.Create();
        RegisterUrlScheme();

        var window = new AppWindow();
        Lifetime.MainWindow = window;
        Lifetime.ShutdownMode = ShutdownMode.OnLastWindowClose;
        window.Show();

        Start(Lifetime.Args ?? []);
    }

    private void ShowUpdateWindow()
    {
        var window = new UpdateWindow();
        Lifetime.MainWindow = window;
        window.Show();
    }
    
    public async Task ReloadInstallationAsync()
    {
        if (!await _reloadSemaphore.WaitAsync(0)) 
            return;
        
        try
        {
            await TaskService.RunDispatcherAsync(() =>
            {
                // TODO add caching service to handle this information
                LeaderboardExport.ClearCache();
                ImageExtensions.ClearCachedBitmaps();
            
                WindowManager.CloseAllPreviews();

                var resettableTypes = Assembly.GetAssembly(typeof(IResettable))?
                    .GetTypes()
                    .Where(t => !t.IsAbstract && t.IsAssignableTo(typeof(IResettable))) ?? [];

                foreach (var type in resettableTypes)
                {
                    if (AppServices.Services.GetService(type) is IResettable resettable)
                        resettable.Reset();
                }
            });

           await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            // get outta here memory!!
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

            await UEParse.LoadCoreSessionAsync();
        }
        finally
        {
            _reloadSemaphore.Release();
        }
    }

    public void HandleUrlScheme(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;

        var path = GetUrlSchemePath(url);
        if (!IsReadyForUrl(path))
        {
            _pendingUrl = url;
            return;
        }

        ProcessUrlScheme(url);
    }

    public void TryFlushPendingUrlScheme()
    {
        if (_pendingUrl is null) return;
        
        var schemePath = GetUrlSchemePath(_pendingUrl);
        if (!IsReadyForUrl(schemePath)) return;

        var pending = _pendingUrl;
        _pendingUrl = null;
        ProcessUrlScheme(pending);
    }

    private static string GetUrlSchemePath(string url)
        => url.Replace($"{SCHEME_NAME}://", string.Empty).SubstringBefore("?");

    private static bool IsReadyForUrl(string path)
    {
        if (path == "auth/callback")
            return true;

        if (path.StartsWith("file/", StringComparison.OrdinalIgnoreCase))
            return UEParse.FinishedLoading && !Files.IsLoading;

        return UEParse.FinishedLoading;
    }

    private void ProcessUrlScheme(string url)
    {
        TaskService.RunDispatcher(() =>
        {
            var request = new RestRequest(url);
            var path = GetUrlSchemePath(url);
            var queryParameters = request.Parameters.GetParameters(ParameterType.QueryString);

            switch (path)
            {
                case "auth/callback":
                {
                    var codeParameter = queryParameters.FirstOrDefault(param => param.Name?.Equals("code") ?? false);
                    if (codeParameter?.Value is not string code) break;

                    TaskService.Run(async () => await SupaBase.ExchangeCode(code));
                    break;
                }
                case var _ when path.StartsWith("file/", StringComparison.OrdinalIgnoreCase):
                {
                    var filePath = Uri.UnescapeDataString(path["file/".Length..]);
                    if (string.IsNullOrWhiteSpace(filePath)) break;

                    if (UEParse.Provider is not null)
                        filePath = UEParse.Provider.FixPath(filePath);

                    Navigation.CreateBuilder<FilesView>()
                        .OnReady<FilesViewModel>(files =>
                        {
                            files.JumpTo(filePath);
                            AppWM.Window.BringToTop();
                        })
                        .Open();
                    break;
                }
                case var _ when path.StartsWith("route"):
                {
                    var routePath = path.Replace("route/", string.Empty);
                    Navigation.OpenRoute(routePath);
                    break;
                }
            }
        });
    }

    private void Start(string[] args)
    {
        if (AppSettings.Account.UseDiscordRichPresence)
            Discord.Initialize();

        Mcp.Sync();

        TaskService.Run(FeatureFlags.Initialize);
        TaskService.Run(AppWM.Initialize);

        if (AppSettings.Installation is { FinishedSetup: true, CurrentProfile: null })
            AppSettings.Installation.Profiles.FirstOrDefault()?.IsSelected = true;

        if (AppSettings.Plugin.Blender.DefaultInstallation is null && AppSettings.Plugin.Blender.Installations.Count > 0)
            AppSettings.Plugin.Blender.Installations[0].IsDefault = true;

        if (AppSettings.Plugin.Blender.AutomaticallySync && Dependencies.FinishedEnsuring)
            TaskService.Run(async () => await AppSettings.Plugin.Blender.SyncInstallations(verbose: false));

        if (AppSettings.Installation.FinishedSetup)
            Navigation.CreateBuilder<HomeView>().Open();

        if (args is { Length: > 0 } && args[0].StartsWith($"{SCHEME_NAME}://", StringComparison.OrdinalIgnoreCase))
            HandleUrlScheme(args[0]);
    }

    private void OnAppExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        if (AppSettings.ShouldSaveOnExit)
            AppSettings.Save();

        Mcp.Stop();
        
        var viewModelTypes = Assembly.GetAssembly(typeof(ViewModelBase))?
            .GetTypes()
            .Where(type => !type.IsAbstract && type.IsAssignableTo(typeof(ViewModelBase))) ?? [];

        foreach (var viewModelType in viewModelTypes)
        {
            if (viewModelType.GetCustomAttribute<TransientAttribute>() is not null)
                continue;

            var viewModel = AppServices.Services.GetService(viewModelType) as ViewModelBase;
            viewModel?.OnApplicationExit();
        }
    }

    private void RegisterUrlScheme()
    {
        try
        {
            var applicationPath = Environment.ProcessPath;

            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{SCHEME_NAME}");
            key.SetValue("", $"URL:{SCHEME_NAME} Protocol");
            key.SetValue("URL Protocol", "");
                
            using var commandKey = key.CreateSubKey(@"shell\open\command");
            commandKey.SetValue("", $"\"{applicationPath}\" \"%1\"");
        }
        catch (Exception e)
        {
            Info.Message("URL Scheme", "Failed to register URL scheme, authentication will not work", InfoBarSeverity.Error, closeTime: 5);
        }
    }
    
    public void Launch(string location, bool shellExecute = true)
    {
        Process.Start(new ProcessStartInfo { FileName = location, UseShellExecute = shellExecute });
    }

    public void LaunchDetached(string location)
    {
        var fullPath = Path.GetFullPath(location);
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{fullPath}\"",
            WorkingDirectory = Path.GetDirectoryName(fullPath) ?? Environment.CurrentDirectory,
            UseShellExecute = true
        });
    }

    public void SetMainWindowTopmost(bool topmost, bool applyImmediately = false)
    {
        var setTopmost = () => {
            if (Lifetime.MainWindow is not { } window)
                return;

            window.Topmost = topmost;
            if (topmost)
                window.Activate();
        };
        
        if (applyImmediately)
            Dispatcher.UIThread.Invoke(setTopmost);
        else
            Dispatcher.UIThread.Post(setTopmost);
    }

    public void RefocusMainWindow()
    {
        var refocus = () => {
            if (Lifetime.MainWindow is not { } window)
                return;

            window.Activate();
        };

        if (Dispatcher.UIThread.CheckAccess())
            refocus();
        else
            Dispatcher.UIThread.Post(refocus);
    }
    
    public void LaunchSelected(string location)
    {
        var argument = "/select, \"" + location +"\"";
        Process.Start("explorer", argument);
    }
    
    public async Task<string?> BrowseFolderDialog(string startLocation = "")
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false, SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(startLocation)});
        var folder = folders.ToArray().FirstOrDefault();

        return folder?.Path.AbsolutePath.Replace("%20", " ");
    }

    public async Task<string?> BrowseFileDialog(string suggestedFileName = "", params FilePickerFileType[] fileTypes)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = fileTypes, SuggestedFileName = suggestedFileName});
        var file = files.ToArray().FirstOrDefault();

        return file?.Path.AbsolutePath.Replace("%20", " ");
    }

    public async Task<string?> SaveFileDialog(string suggestedFileName = "", params FilePickerFileType[] fileTypes)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {FileTypeChoices = fileTypes, SuggestedFileName = suggestedFileName});
        return file?.Path.AbsolutePath.Replace("%20", " ");
    }

    public void RestartWithMessage(string title, string content, Action? onRestart = null, bool mandatory = false)
    {
        Info.Dialog(title, content, canClose: !mandatory, buttons:
        [
            new DialogButton
            {
                Text = "Restart",
                IsPrimary = true,
                Action = () =>
                {
                    onRestart?.Invoke();
                    Restart();
                }
            },
            new DialogButton
            {
                Text = "Cancel"
            }
        ]);
    }
    
    public void Restart()
    {
        Launch(AppDomain.CurrentDomain.FriendlyName, false);
        Shutdown();
    }

    public void Shutdown()
    {
        Lifetime.Shutdown();
    }
}