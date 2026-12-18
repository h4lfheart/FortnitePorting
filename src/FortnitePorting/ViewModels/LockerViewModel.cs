using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CUE4Parse.Utils;
using FortnitePorting.Framework;
using FortnitePorting.Models.Assets.Asset;
using FortnitePorting.Models.Assets.Base;
using FortnitePorting.Models.Assets.Loading;
using FortnitePorting.Models.Locker;
using FortnitePorting.Services;
using Newtonsoft.Json;

namespace FortnitePorting.ViewModels;

public partial class LockerViewModel(AssetLoaderService assetLoader) : ViewModelBase
{
    private const int PageSize = 72;

    [ObservableProperty]
    private AssetLoaderService _assetLoader = assetLoader;

    [ObservableProperty]
    private ObservableCollection<LockerCategoryOption> _categories =
    [
        new(EExportType.Outfit, "Outfits"),
        new(EExportType.Backpack, "Back Blings"),
        new(EExportType.Pickaxe, "Pickaxes"),
        new(EExportType.Glider, "Gliders"),
        new(EExportType.Emote, "Emotes"),
        new(EExportType.Emoticon, "Emoticons"),
        new(EExportType.Spray, "Sprays"),
        new(EExportType.Banner, "Banners"),
        new(EExportType.LoadingScreen, "Loading Screens"),
        new(EExportType.Pet, "Pets"),
        new(EExportType.Toy, "Toys"),
        new(EExportType.SideKick, "Sidekicks"),
        new(EExportType.Kicks, "Kicks")
    ];

    [ObservableProperty]
    private ObservableCollection<BaseAssetItem> _visibleItems = [];

    [ObservableProperty]
    private ObservableCollection<LockerPreset> _presets = [];

    [ObservableProperty]
    private LockerPreset? _selectedPreset;

    [ObservableProperty]
    private BaseAssetItem? _selectedAsset;

    [ObservableProperty]
    private string _selectedCategoryLabel = "Outfits";

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _presetName = "My Locker";

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = "Preparing the local cosmetic catalog...";

    [ObservableProperty]
    private string _equippedOutfit = "None";

    [ObservableProperty]
    private string _equippedBackBling = "None";

    [ObservableProperty]
    private string _equippedPickaxe = "None";

    [ObservableProperty]
    private string _equippedGlider = "None";

    [ObservableProperty]
    private string _equippedEmote = "None";

    private string _outfitPath = string.Empty;
    private string _backBlingPath = string.Empty;
    private string _pickaxePath = string.Empty;
    private string _gliderPath = string.Empty;
    private string _emotePath = string.Empty;

    private AssetLoader? _observedLoader;
    private bool _suppressSearchChange;
    private int _visibleLimit = PageSize;
    private int _searchRevision;

    public int FilteredCount => AssetLoader.ActiveLoader?.Filtered.Count ?? 0;
    public bool CanLoadMore => VisibleItems.Count < FilteredCount;
    public bool HasNoItems => !IsLoading && FilteredCount == 0;
    public string ItemsSummary => $"Showing {VisibleItems.Count:N0} of {FilteredCount:N0} local items";

    public override async Task Initialize()
    {
        await LoadPresetsAsync();

        if (Categories.Count > 0)
            await SelectCategoryAsync(Categories[0]);
    }

    public async Task SelectCategoryAsync(LockerCategoryOption category)
    {
        if (category is null)
            return;

        IsLoading = true;
        StatusMessage = $"Loading {category.Label.ToLowerInvariant()} from the local installation...";
        SelectedAsset = null;
        _visibleLimit = PageSize;

        foreach (var item in Categories)
            item.IsSelected = item == category;

        SelectedCategoryLabel = category.Label;

        _suppressSearchChange = true;
        SearchText = string.Empty;
        _suppressSearchChange = false;

        var loader = AssetLoader.Get(category.Type);
        AssetLoader.Set(category.Type);
        loader.SearchFilter = string.Empty;
        AttachToLoader(loader);

        await loader.Load();
        await RefreshVisibleItemsAsync();

        IsLoading = false;
        StatusMessage = $"{FilteredCount:N0} {category.Label.ToLowerInvariant()} found in the local catalog. No account ownership check is used.";
        OnPropertyChanged(nameof(HasNoItems));
        OnPropertyChanged(nameof(CanLoadMore));
        OnPropertyChanged(nameof(ItemsSummary));
    }

    public async Task SelectAssetAsync(BaseAssetItem item)
    {
        if (item is null)
            return;

        if (item is AssetItem assetItem)
            await assetItem.LoadBitmapAsync();

        SelectedAsset = item;

        var displayName = item.CreationData.DisplayName;
        var path = item is AssetItem selectedAsset
            ? selectedAsset.CreationData.Object.GetPathName()
            : item.CreationData.ID;

        switch (item.CreationData.ExportType)
        {
            case EExportType.Outfit:
                EquippedOutfit = displayName;
                _outfitPath = path;
                break;
            case EExportType.Backpack:
                EquippedBackBling = displayName;
                _backBlingPath = path;
                break;
            case EExportType.Pickaxe:
                EquippedPickaxe = displayName;
                _pickaxePath = path;
                break;
            case EExportType.Glider:
                EquippedGlider = displayName;
                _gliderPath = path;
                break;
            case EExportType.Emote:
                EquippedEmote = displayName;
                _emotePath = path;
                break;
        }

        StatusMessage = $"{displayName} selected. Selection is local to this simulator.";
    }

    [RelayCommand]
    private async Task LoadMore()
    {
        if (!CanLoadMore || IsLoading)
            return;

        _visibleLimit += PageSize;
        await RefreshVisibleItemsAsync();
    }

    [RelayCommand]
    private async Task SavePreset()
    {
        var name = PresetName.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            StatusMessage = "Enter a name for this preset first.";
            return;
        }

        var safeName = new string(name
            .Where(character => !Path.GetInvalidFileNameChars().Contains(character))
            .ToArray());

        if (string.IsNullOrWhiteSpace(safeName))
        {
            StatusMessage = "The preset name is not a valid file name.";
            return;
        }

        var preset = new LockerPreset
        {
            Name = name,
            OutfitName = EquippedOutfit,
            OutfitPath = _outfitPath,
            BackBlingName = EquippedBackBling,
            BackBlingPath = _backBlingPath,
            PickaxeName = EquippedPickaxe,
            PickaxePath = _pickaxePath,
            GliderName = EquippedGlider,
            GliderPath = _gliderPath,
            EmoteName = EquippedEmote,
            EmotePath = _emotePath
        };

        var directory = GetPresetDirectory();
        Directory.CreateDirectory(directory);
        var filePath = Path.Combine(directory, $"{safeName}.json");

        await File.WriteAllTextAsync(filePath, JsonConvert.SerializeObject(preset, Formatting.Indented));
        await LoadPresetsAsync();

        SelectedPreset = Presets.FirstOrDefault(item =>
            string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));

        StatusMessage = $"Preset '{name}' saved on this computer.";
    }

    [RelayCommand]
    public void LoadSelectedPreset()
    {
        if (SelectedPreset is not { } preset)
        {
            StatusMessage = "Select a saved preset first.";
            return;
        }

        EquippedOutfit = preset.OutfitName;
        _outfitPath = preset.OutfitPath;
        EquippedBackBling = preset.BackBlingName;
        _backBlingPath = preset.BackBlingPath;
        EquippedPickaxe = preset.PickaxeName;
        _pickaxePath = preset.PickaxePath;
        EquippedGlider = preset.GliderName;
        _gliderPath = preset.GliderPath;
        EquippedEmote = preset.EmoteName;
        _emotePath = preset.EmotePath;

        StatusMessage = $"Loaded '{preset.Name}'. These selections are ready for the 3D preview stage.";
    }

    partial void OnSearchTextChanged(string value)
    {
        if (_suppressSearchChange || AssetLoader.ActiveLoader is not { } loader)
            return;

        loader.SearchFilter = value;
        _visibleLimit = PageSize;

        var revision = Interlocked.Increment(ref _searchRevision);
        TaskService.Run(async () =>
        {
            await Task.Delay(140);
            if (revision != Volatile.Read(ref _searchRevision))
                return;

            await RefreshVisibleItemsAsync();
        });
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoItems));
    }

    private void AttachToLoader(AssetLoader loader)
    {
        if (_observedLoader is not null)
            _observedLoader.Filtered.CollectionChanged -= OnFilteredItemsChanged;

        _observedLoader = loader;
        _observedLoader.Filtered.CollectionChanged += OnFilteredItemsChanged;
    }

    private void OnFilteredItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        TaskService.Run(async () => await RefreshVisibleItemsAsync());
    }

    private async Task RefreshVisibleItemsAsync()
    {
        var loader = AssetLoader.ActiveLoader;
        if (loader is null)
            return;

        BaseAssetItem[] page = [];

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            page = loader.Filtered.Take(_visibleLimit).ToArray();
            VisibleItems.Clear();

            foreach (var item in page)
                VisibleItems.Add(item);

            OnPropertyChanged(nameof(FilteredCount));
            OnPropertyChanged(nameof(CanLoadMore));
            OnPropertyChanged(nameof(HasNoItems));
            OnPropertyChanged(nameof(ItemsSummary));
        });

        var iconTasks = page
            .OfType<AssetItem>()
            .Select(item => item.LoadBitmapAsync());

        await Task.WhenAll(iconTasks);
    }

    private async Task LoadPresetsAsync()
    {
        var directory = GetPresetDirectory();
        Directory.CreateDirectory(directory);

        var loadedPresets = new List<LockerPreset>();
        foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                var json = await File.ReadAllTextAsync(file);
                if (JsonConvert.DeserializeObject<LockerPreset>(json) is { } preset)
                    loadedPresets.Add(preset);
            }
            catch
            {
                // Ignore an invalid preset without preventing the remaining presets from loading.
            }
        }

        loadedPresets.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            Presets.Clear();
            foreach (var preset in loadedPresets)
                Presets.Add(preset);

            SelectedPreset = Presets.FirstOrDefault();
        });
    }

    private static string GetPresetDirectory()
        => Path.Combine(App.DataFolder.FullName, "LockerPresets");

    public override void OnApplicationExit()
    {
        if (_observedLoader is not null)
            _observedLoader.Filtered.CollectionChanged -= OnFilteredItemsChanged;
    }
}
