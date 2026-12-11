using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Threading;
using CUE4Parse.Utils;
using FortnitePorting.Application;
using FortnitePorting.Controls.Navigation.Sidebar;
using FortnitePorting.Framework;
using FortnitePorting.Views;
using FortnitePorting.Views.Settings;
using FortnitePorting.Views.Setup;
using FortnitePorting.WindowModels;
using Microsoft.Extensions.DependencyInjection;

namespace FortnitePorting.Services;

public class NavigationService : IService
{
    public readonly NavigatorContext App;
    public readonly NavigatorContext Setup;
    public readonly NavigatorContext Assets;
    public readonly NavigatorContext Plugin;
    public readonly NavigatorContext Settings;
    public readonly NavigatorContext ExportSettings;
    public readonly NavigatorContext Leaderboard;

    private readonly AppWindowModel _appWindow;
    private readonly List<NavigatorContext> _contexts = [];
    private readonly Dictionary<Type, Destination> _destinations = [];
    private readonly Dictionary<Type, NavigatorContext> _nestedByHost = [];
    private readonly Dictionary<Type, Action> _onReady = [];

    public NavigationService(AppWindowModel appWindow)
    {
        _appWindow = appWindow;
        App = RegisterContext(string.Empty);
        Setup = RegisterContext("Setup");
        Assets = RegisterContext("Assets");
        Plugin = RegisterContext("Plugin");
        Settings = RegisterContext("Settings");
        ExportSettings = RegisterContext("Export");
        Leaderboard = RegisterContext("Leaderboard");
        RegisterDestinations();
    }

    public NavigationBuilder CreateBuilder<TView>() where TView : Control
    {
        return new NavigationBuilder(this, typeof(TView));
    }

    public void OpenRoute(string routePath)
    {
        var routes = routePath.Split("/");
        var buildPath = string.Empty;
        foreach (var route in routes)
        {
            var targetContext = _contexts.FirstOrDefault(context => context.Name.Equals(buildPath.SubstringBeforeLast("/"), StringComparison.OrdinalIgnoreCase)) ?? App;
            targetContext.Open(route);

            buildPath += $"{route}/";
        }
    }

    public void NotifyViewReady(Type viewType)
    {
        if (_nestedByHost.TryGetValue(viewType, out var nested))
            nested.MarkHostReady();

        if (_onReady.Remove(viewType, out var ready))
            ready();
    }

    internal void Commit(object destination, object? selection, Action? ready)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            CommitCore(destination, selection, ready);
            return;
        }

        TaskService.RunDispatcher(() => CommitCore(destination, selection, ready));
    }

    private void CommitCore(object destination, object? selection, Action? ready)
    {
        if (destination is not Type viewType || !_destinations.TryGetValue(viewType, out var registered))
            return;

        if (ready is not null)
            _onReady[viewType] = ready;

        if (registered.Kind is DestinationKind.Child)
        {
            registered.Context!.Open(viewType);
            Present(registered.Parent!);
            return;
        }

        if (selection is not null && registered.Nested is not null)
            registered.Nested.Open(selection);

        Present(viewType);
    }

    private void Present(Type viewType)
    {
        if (!_destinations.TryGetValue(viewType, out var destination))
            return;

        switch (destination.Kind)
        {
            case DestinationKind.AppPage:
                _appWindow.CloseSettings();
                App.Open(viewType);
                break;
            case DestinationKind.Overlay:
                _appWindow.OpenSettings();
                break;
            case DestinationKind.SetupHost:
                _appWindow.SetupViewContent ??= new SetupView();
                break;
        }
    }

    private NavigatorContext RegisterContext(string name)
    {
        var context = new NavigatorContext(this, name);
        _contexts.Add(context);
        return context;
    }

    private void RegisterAppPage<TView>(NavigatorContext? nested = null)
    {
        var viewType = typeof(TView);
        _destinations[viewType] = new Destination
        {
            Kind = DestinationKind.AppPage,
            Nested = nested
        };

        if (nested is not null)
            _nestedByHost[viewType] = nested;
    }

    private void RegisterOverlay<TView>(NavigatorContext nested)
    {
        var viewType = typeof(TView);
        _destinations[viewType] = new Destination
        {
            Kind = DestinationKind.Overlay,
            Nested = nested
        };
        _nestedByHost[viewType] = nested;
    }

    private void RegisterSetup<TView>(NavigatorContext nested)
    {
        var viewType = typeof(TView);
        _destinations[viewType] = new Destination
        {
            Kind = DestinationKind.SetupHost,
            Nested = nested
        };
        _nestedByHost[viewType] = nested;
    }

    private void RegisterChild<TParent, TChild>()
    {
        var parent = _destinations[typeof(TParent)];
        _destinations[typeof(TChild)] = new Destination
        {
            Kind = DestinationKind.Child,
            Context = parent.Nested,
            Parent = typeof(TParent)
        };
    }

    private void RegisterDestinations()
    {
        RegisterAppPage<HomeView>();
        RegisterAppPage<AssetsView>(Assets);
        RegisterAppPage<FilesView>();
        RegisterAppPage<MapView>();
        RegisterAppPage<MusicView>();
        RegisterAppPage<PluginView>(Plugin);
        RegisterAppPage<ExportSettingsView>(ExportSettings);
        RegisterAppPage<ChatView>();
        RegisterAppPage<LeaderboardView>(Leaderboard);

        RegisterOverlay<SettingsView>(Settings);
        RegisterChild<SettingsView, ApplicationSettingsView>();
        RegisterChild<SettingsView, InstallationSettingsView>();
        RegisterChild<SettingsView, AccountSettingsView>();
        RegisterChild<SettingsView, DeveloperSettingsView>();
        RegisterChild<SettingsView, McpSettingsView>();
        RegisterChild<SettingsView, ConsoleView>();

        RegisterSetup<SetupView>(Setup);
        RegisterChild<SetupView, WelcomeSetupView>();
        RegisterChild<SetupView, ApplicationSetupView>();
        RegisterChild<SetupView, InstallationSetupView>();
        RegisterChild<SetupView, OnlineSetupView>();
        RegisterChild<SetupView, FinishedSetupView>();
    }

    private enum DestinationKind
    {
        AppPage,
        Overlay,
        SetupHost,
        Child
    }

    private sealed class Destination
    {
        public required DestinationKind Kind { get; init; }
        public NavigatorContext? Context { get; init; }
        public NavigatorContext? Nested { get; init; }
        public Type? Parent { get; init; }
    }
}

public sealed class NavigationBuilder
{
    private readonly NavigationService _navigation;
    private readonly object _destination;
    private object? _selection;
    private Action? _ready;

    internal NavigationBuilder(NavigationService navigation, object destination)
    {
        _navigation = navigation;
        _destination = destination;
    }

    public NavigationBuilder OnReady<TViewModel>(Action<TViewModel> ready) where TViewModel : ViewModelBase
    {
        _ready = () => ready(AppServices.Services.GetRequiredService<TViewModel>());
        return this;
    }

    public NavigationBuilder Select(object selection)
    {
        _selection = selection;
        return this;
    }

    public void Open()
    {
        _navigation.Commit(_destination, _selection, _ready);
    }
}

public class NavigatorContext
{
    public string Name;
    public Func<bool>? IsHostActive;

    private readonly NavigationService _navigation;
    private Sidebar? _sidebar;
    private Panel? _contentHost;
    private Control? _activeView;
    private bool _hostOnly;
    private bool _hostReady;
    private bool _applyingHostReady;
    private object? _pendingTarget;

    private readonly Dictionary<Type, Control> _cachedViews = new();
    private readonly Dictionary<Type, Func<object, Type?>> _typeResolvers = new();
    private readonly Dictionary<Type, Action<object>> _behaviorResolvers = new();

    public NavigatorContext(NavigationService navigation, string name)
    {
        _navigation = navigation;
        Name = name;
    }

    public void Initialize(Sidebar sidebar, Panel? contentHost = null)
    {
        _sidebar = sidebar;
        _contentHost = contentHost;

        RegisterRouteResolver(sidebar);
    }

    public void Initialize(Panel contentHost)
    {
        _contentHost = contentHost;
        _hostOnly = true;
    }

    private void RegisterRouteResolver(Sidebar sidebar)
    {
        AddTypeResolver<string>(route =>
        {
            var targetMenuItem = sidebar.GetAllButtons()
                .FirstOrDefault(item => item.Text.Replace(" ", string.Empty).Equals(route, StringComparison.OrdinalIgnoreCase));
            if (targetMenuItem is null) return null;
            if (!targetMenuItem.IsEffectivelyEnabled) return null;

            var tag = targetMenuItem.Tag;
            return tag switch
            {
                Type itemType => itemType,
                null => null,
                _ => _typeResolvers.GetValueOrDefault(tag.GetType())?.Invoke(tag)
            };
        });
    }

    public void AddTypeResolver<T>(Func<T, Type?> resolver)
    {
        _typeResolvers[typeof(T)] = obj => resolver.Invoke((T) obj);
    }

    public void AddBehaviorResolver<T>(Action<T> resolver)
    {
        _behaviorResolvers[typeof(T)] = obj => resolver.Invoke((T) obj);
        TryApplyPending();
    }

    public void MarkHostReady()
    {
        _hostReady = true;
        _applyingHostReady = true;
        TryApplyPending();
        _applyingHostReady = false;
    }

    public void OpenInitial<T>()
    {
        OpenInitial(typeof(T));
    }

    public void OpenInitial(object defaultTarget)
    {
        var hadPending = _pendingTarget is not null;
        TryApplyPending();
        if (!hadPending)
            Open(defaultTarget);
    }

    public void Open<T>()
    {
        Open(typeof(T));
    }

    public void Open(object? obj)
    {
        if (obj is null) return;

        if (Dispatcher.UIThread.CheckAccess())
        {
            Queue(obj);
            return;
        }

        TaskService.RunDispatcher(() => Queue(obj));
    }

    private bool TryApplyPending()
    {
        if (_pendingTarget is null || !CanNavigate(_pendingTarget))
            return false;

        var target = _pendingTarget;
        _pendingTarget = null;
        Apply(target);
        return true;
    }

    public bool IsTabOpen<T>()
    {
        return IsTabOpen(typeof(T));
    }

    public bool IsTabOpen(object? obj)
    {
        if (obj is null || _contentHost is null)
            return false;

        var viewType = ResolveViewType(obj);
        if (viewType is null)
            return false;

        if (Dispatcher.UIThread.CheckAccess())
            return IsShowing(viewType);

        var isOpen = false;
        TaskService.RunDispatcher(() => isOpen = IsShowing(viewType));
        return isOpen;
    }

    public bool IsShowing(Type viewType)
    {
        return _contentHost is not null && _activeView?.GetType() == viewType;
    }

    private void Queue(object obj)
    {
        _pendingTarget = obj;
        TryApplyPending();
    }

    private bool CanNavigate(object obj)
    {
        if (_behaviorResolvers.ContainsKey(obj.GetType()))
            return _sidebar is not null && (_applyingHostReady || (_hostReady && (IsHostActive?.Invoke() ?? true)));

        if (ResolveViewType(obj) is null)
            return false;

        if (_contentHost is null)
            return false;

        if (_sidebar is null && !_hostOnly)
            return false;

        return true;
    }

    private void Apply(object obj)
    {
        if (_behaviorResolvers.TryGetValue(obj.GetType(), out var behaviorResolver))
            behaviorResolver.Invoke(obj);

        if (_sidebar is not null)
        {
            var button = _sidebar.GetAllButtons().FirstOrDefault(item => item.Tag?.Equals(obj) ?? false);
            _sidebar.SelectButton(button, raiseEvent: false);
        }

        var viewType = ResolveViewType(obj);
        if (viewType is null || _contentHost is null)
            return;

        if (IsShowing(viewType))
        {
            NotifyInitializedContent(viewType);
            return;
        }

        NavigateHosted(viewType);
    }

    private void NavigateHosted(Type viewType)
    {
        if (_contentHost is null) return;

        if (!_cachedViews.TryGetValue(viewType, out var nextView))
        {
            if (Activator.CreateInstance(viewType) is not Control created) return;
            nextView = created;
            _cachedViews[viewType] = nextView;
            _contentHost.Children.Add(nextView);
        }

        var previousView = _activeView;
        _activeView = nextView;

        if (previousView is not null && previousView != nextView)
            previousView.IsVisible = false;

        nextView.IsVisible = true;
        nextView.Opacity = 1;

        NotifyInitializedContent(viewType);
    }

    private void NotifyInitializedContent(Type viewType)
    {
        if (_activeView is not Control content || content.GetType() != viewType)
            return;

        if (content.DataContext is ViewModelBase { IsInitialized: true })
            _navigation.NotifyViewReady(viewType);
    }

    private Type? ResolveViewType(object obj)
    {
        return obj switch
        {
            Type type => type,
            _ => _typeResolvers.GetValueOrDefault(obj.GetType())?.Invoke(obj)
        };
    }
}
