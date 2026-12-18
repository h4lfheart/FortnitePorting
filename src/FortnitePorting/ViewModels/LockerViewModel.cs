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
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Animation;
using CUE4Parse.UE4.Assets.Exports.SkeletalMesh;
using CUE4Parse.UE4.Assets.Exports.StaticMesh;
using FortnitePorting.Windows;
using FortnitePorting.Framework;
using FortnitePorting.Models.Assets.Asset;
using FortnitePorting.Models.Assets.Base;
using FortnitePorting.Models.Assets.Loading;
using FortnitePorting.Models.Locker;
using FortnitePorting.Services;
using Newtonsoft.Json;

namespace FortnitePorting.ViewModels;

public partial class LockerViewModel(AssetLoaderService assetLoader, LockerUiCompilerService uiCompiler, CUE4ParseService ueParse) : ViewModelBase
{
    private const int PageSize = 72;

    [ObservableProperty]
    private AssetLoaderService _assetLoader = assetLoader;

    [ObservableProperty]
    private LockerUiCompilerService _uiCompiler = uiCompiler;

    private readonly CUE4ParseService _ueParse = ueParse;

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
        new(EExportType.Kicks, "Kicks"),
        new(EExportType.Vehicle, "Cars"),
        new(EExportType.FestivalGuitar, "Festival Guitar"),
        new(EExportType.FestivalBass, "Festival Bass"),
        new(EExportType.FestivalKeytar, "Festival Keytar"),
        new(EExportType.FestivalDrum, "Festival Drums"),
        new(EExportType.FestivalMic, "Festival Microphone")
    ];

    [ObservableProperty]
    private ObservableCollection<BaseAssetItem> _visibleItems = [];

    [ObservableProperty]
    private ObservableCollection<LockerPreset> _presets = [];

    [ObservableProperty]
    private ObservableCollection<LockerEquippedSlot> _equippedSlots = [];

    [ObservableProperty]
    private ObservableCollection<LockerEmoteWheelEntry> _emoteWheelItems = [];

    [ObservableProperty]
    private ObservableCollection<string> _sortModes = ["A-Z", "Season", "Rarity", "Series"];

    [ObservableProperty]
    private ObservableCollection<string> _filterModes = ["All", "Favorites", "Archived"];

    [ObservableProperty]
    private ObservableCollection<string> _advancedFilterModes = ["Any", "Has Set", "Has Series"];

    [ObservableProperty]
    private string _advancedFilter = "Any";

    [ObservableProperty]
    private ObservableCollection<string> _presetGroups = ["Full", "Character", "Emotes", "Lobby", "Instruments", "Cars"];

    [ObservableProperty]
    private string _sortMode = "Season";

    [ObservableProperty]
    private string _activeFilter = "All";

    [ObservableProperty]
    private string _presetGroup = "Full";

    [ObservableProperty]
    private bool _descendingSort;

    [ObservableProperty]
    private LockerPreset? _selectedPreset;

    [ObservableProperty]
    private BaseAssetItem? _selectedAsset;

    [ObservableProperty]
    private string _selectedMetadata = string.Empty;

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
    private readonly HashSet<string> _archivedAssetIds = new(StringComparer.OrdinalIgnoreCase);
    private bool _suppressSearchChange;
    private int _visibleLimit = PageSize;
    private int _searchRevision;

    public int FilteredCount => GetVisibleSource().Length;
    public bool CanLoadMore => VisibleItems.Count < FilteredCount;
    public bool HasNoItems => !IsLoading && FilteredCount == 0;
    public string ItemsSummary => $"Showing {VisibleItems.Count:N0} of {FilteredCount:N0} {ActiveFilter.ToLowerInvariant()} items";
    public bool IsSelectedArchived => SelectedAsset is not null && _archivedAssetIds.Contains(GetStableAssetId(SelectedAsset));
    public string FavoriteActionLabel => SelectedAsset?.IsFavorite == true ? "Remove favorite" : "Add favorite";
    public string ArchiveActionLabel => IsSelectedArchived ? "Restore item" : "Archive item";

    public override async Task Initialize()
    {
        await LoadArchiveAsync();
        await LoadPresetsAsync();
        await UiCompiler.LoadStatusAsync();

        if (!UiCompiler.IsCompiled)
        {
            StatusMessage = "First start: compile the local UI resources to finish setting up the Locker.";
            return;
        }

        if (Categories.Count > 0)
            await SelectCategoryAsync(Categories[0]);
    }

    [RelayCommand]
    private async Task CompileUiAssets()
    {
        try
        {
            await UiCompiler.CompileAsync();

            if (UiCompiler.IsCompiled && Categories.Count > 0)
                await SelectCategoryAsync(Categories[0]);
        }
        catch (Exception exception)
        {
            StatusMessage = $"UI resource compilation failed: {exception.Message}";
        }
    }

    public bool CanPreviewSelectedAsset => SelectedAsset is AssetItem;

    partial void OnSelectedAssetChanged(BaseAssetItem? value)
    {
        OnPropertyChanged(nameof(CanPreviewSelectedAsset));
        OnPropertyChanged(nameof(IsSelectedArchived));
        OnPropertyChanged(nameof(FavoriteActionLabel));
        OnPropertyChanged(nameof(ArchiveActionLabel));
        SelectedMetadata = value is AssetItem asset
            ? BuildSelectedMetadata(asset)
            : value?.CreationData.Description ?? string.Empty;
    }

    partial void OnAdvancedFilterChanged(string value)
    {
        _visibleLimit = PageSize;
        TaskService.Run(async () => await RefreshVisibleItemsAsync());
    }

    partial void OnActiveFilterChanged(string value)
    {
        _visibleLimit = PageSize;
        TaskService.Run(async () => await RefreshVisibleItemsAsync());
    }

    partial void OnSortModeChanged(string value)
    {
        UpdateActiveLoaderSort();
        _visibleLimit = PageSize;
        TaskService.Run(async () => await RefreshVisibleItemsAsync());
    }

    partial void OnDescendingSortChanged(bool value)
    {
        UpdateActiveLoaderSort();
        _visibleLimit = PageSize;
        TaskService.Run(async () => await RefreshVisibleItemsAsync());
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
        ApplySortOptions(loader);
        AttachToLoader(loader);

        await loader.Load();
        await RefreshVisibleItemsAsync();

        IsLoading = false;
        StatusMessage = $"{category.Label} catalog ready. Every item listed here is selectable within this simulator.";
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

        SetEquippedSlot(item.CreationData.ExportType, displayName, path);

        StatusMessage = $"{displayName} selected. Selection is local to this simulator.";
    }

    [RelayCommand]
    private void UnequipSelectedSlot()
    {
        var type = SelectedAsset?.CreationData.ExportType ?? AssetLoader.ActiveLoader?.Type;
        if (type is null)
        {
            StatusMessage = "Choose a cosmetic category before clearing a slot.";
            return;
        }

        SetEquippedSlot(type.Value, "None", string.Empty);
        var label = Categories.FirstOrDefault(category => category.Type == type.Value)?.Label ?? type.Value.ToString();
        StatusMessage = $"Cleared the {label} slot. This change is local to the simulator.";
    }

    [RelayCommand]
    private async Task PreviewSelectedAsset()
    {
        if (SelectedAsset is not AssetItem selectedAsset)
        {
            StatusMessage = "Select a cosmetic asset before opening the 3D preview.";
            return;
        }

        try
        {
            var definition = selectedAsset.CreationData.Object;
            var previewObjects = new List<UObject>();
            UAnimationAsset? animation = null;
            var overlaySkeletalMeshes = false;

            if (selectedAsset.CreationData.ExportType == EExportType.Outfit)
            {
                previewObjects.AddRange(ResolveOutfitMeshes(selectedAsset));
                animation = _ueParse.MaleLobbyMontages.FirstOrDefault();
                overlaySkeletalMeshes = true;
            }
            else if (selectedAsset.CreationData.ExportType == EExportType.Emote)
            {
                animation = definition.GetOrDefault<UAnimMontage?>("Animation")
                    ?? definition.GetOrDefault<UAnimMontage?>("FrontEndAnimation")
                    ?? definition.GetOrDefault<UAnimMontage?>("AnimationFemaleOverride");

                var equippedOutfit = AssetLoader.Get(EExportType.Outfit).Source.Items
                    .OfType<AssetItem>()
                    .FirstOrDefault(item =>
                        string.Equals(item.CreationData.Object.GetPathName(), _outfitPath, StringComparison.OrdinalIgnoreCase));

                if (equippedOutfit is not null)
                    previewObjects.AddRange(ResolveOutfitMeshes(equippedOutfit));

                if (previewObjects.Count == 0 && _ueParse.Provider is not null)
                {
                    var baseMesh = await _ueParse.Provider.SafeLoadPackageObjectAsync<USkeletalMesh>(
                        "/FortniteGame/Content/Characters/Player/Male/Medium/Base/SK_M_MALE_Base_Skeleton");
                    if (baseMesh is not null)
                        previewObjects.Add(baseMesh);
                }

                overlaySkeletalMeshes = true;
            }
            else
            {
                AddDirectPreviewMeshes(definition, previewObjects);

                var nestedDefinition = definition.GetOrDefault<UObject?>("WeaponDefinition")
                    ?? definition.GetOrDefault<UObject?>("Template");

                if (nestedDefinition is not null)
                    AddDirectPreviewMeshes(nestedDefinition, previewObjects);
            }

            if (previewObjects.Count == 0)
            {
                StatusMessage = "No compatible 3D mesh was found for this item in the current Fortnite installation.";
                return;
            }

            ModelPreviewWindow.Preview(previewObjects, animation, overlaySkeletalMeshes);
            StatusMessage = $"Opened 3D preview for {selectedAsset.CreationData.DisplayName}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the 3D preview: {exception.Message}";
        }
    }

    private static List<USkeletalMesh> ResolveOutfitMeshes(AssetItem outfit)
    {
        var meshes = new List<USkeletalMesh>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddMesh(USkeletalMesh? mesh)
        {
            if (mesh is null)
                return;

            var path = mesh.GetPathName();
            if (seenPaths.Add(path))
                meshes.Add(mesh);
        }

        var heroDefinition = outfit.CreationData.Object.GetOrDefault<UObject?>("HeroDefinition");
        if (heroDefinition is null)
            return meshes;

        var specializations = heroDefinition.GetOrDefault<UObject[]>("Specializations", []);
        foreach (var specialization in specializations.Take(1))
        {
            var characterParts = specialization.GetOrDefault<UObject[]>("CharacterParts", []);
            foreach (var part in characterParts)
                AddMesh(part.GetOrDefault<USkeletalMesh?>("SkeletalMesh"));
        }

        if (meshes.Count == 0)
        {
            var directParts = heroDefinition.GetOrDefault<UObject[]>("CharacterParts", []);
            foreach (var part in directParts)
                AddMesh(part.GetOrDefault<USkeletalMesh?>("SkeletalMesh"));
        }

        if (meshes.Count == 0)
            AddMesh(outfit.CreationData.Object.GetOrDefault<USkeletalMesh?>("SkeletalMesh"));

        return meshes;
    }

    private static void AddDirectPreviewMeshes(UObject definition, ICollection<UObject> output)
    {
        var skeletalMesh =
            definition.GetOrDefault<USkeletalMesh?>("SkeletalMesh")
            ?? definition.GetOrDefault<USkeletalMesh?>("WeaponMeshOverride")
            ?? definition.GetOrDefault<USkeletalMesh?>("PickupSkeletalMesh")
            ?? definition.GetOrDefault<USkeletalMesh?>("WeaponMeshOffhandOverride");

        var staticMesh =
            definition.GetOrDefault<UStaticMesh?>("StaticMesh")
            ?? definition.GetOrDefault<UStaticMesh?>("PickupStaticMesh");

        if (skeletalMesh is not null && !output.Contains(skeletalMesh))
            output.Add(skeletalMesh);

        if (staticMesh is not null && !output.Contains(staticMesh))
            output.Add(staticMesh);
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

        var presetItems = EquippedSlots
            .Where(slot => IsSlotInPresetGroup(slot.Type, PresetGroup))
            .ToDictionary(
                slot => slot.Type.ToString(),
                slot => new LockerPresetItem { Name = slot.Name, Path = slot.Path },
                StringComparer.OrdinalIgnoreCase);

        var preset = new LockerPreset
        {
            SchemaVersion = 2,
            Name = name,
            Group = PresetGroup,
            Items = presetItems,
            EmoteWheel = PresetGroup is "Full" or "Emotes"
                ? EmoteWheelItems.Select(item => new LockerPresetItem { Name = item.Name, Path = item.Path }).ToList()
                : [],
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
        var filePath = Path.Combine(directory, GetPresetFileName(safeName, PresetGroup));

        await File.WriteAllTextAsync(filePath, JsonConvert.SerializeObject(preset, Formatting.Indented));
        await LoadPresetsAsync();

        SelectedPreset = Presets.FirstOrDefault(item =>
            string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.Group, PresetGroup, StringComparison.OrdinalIgnoreCase));

        StatusMessage = $"'{name}' ({PresetGroup}) saved on this computer.";
    }

    [RelayCommand]
    public void LoadSelectedPreset()
    {
        if (SelectedPreset is not { } preset)
        {
            StatusMessage = "Select a saved preset first.";
            return;
        }

        var group = string.IsNullOrWhiteSpace(preset.Group) ? "Full" : preset.Group;
        ClearEquippedGroup(group);

        if (preset.SchemaVersion >= 2)
        {
            foreach (var (typeName, entry) in preset.Items)
            {
                if (entry is null || !Enum.TryParse<EExportType>(typeName, true, out var type))
                    continue;

                if (!IsSlotInPresetGroup(type, group))
                    continue;

                SetEquippedSlot(type, entry.Name, entry.Path);
            }
        }
        else
        {
            // Read presets created by early simulator versions.
            if (group is "Full" or "Character")
            {
                SetEquippedSlot(EExportType.Outfit, preset.OutfitName, preset.OutfitPath);
                SetEquippedSlot(EExportType.Backpack, preset.BackBlingName, preset.BackBlingPath);
                SetEquippedSlot(EExportType.Pickaxe, preset.PickaxeName, preset.PickaxePath);
                SetEquippedSlot(EExportType.Glider, preset.GliderName, preset.GliderPath);
            }

            if (group is "Full" or "Emotes")
                SetEquippedSlot(EExportType.Emote, preset.EmoteName, preset.EmotePath);
        }

        if (group is "Full" or "Emotes")
        {
            EmoteWheelItems.Clear();
            foreach (var item in (preset.EmoteWheel ?? []).Take(6))
            {
                EmoteWheelItems.Add(new LockerEmoteWheelEntry
                {
                    SlotNumber = EmoteWheelItems.Count + 1,
                    Name = item.Name,
                    Path = item.Path
                });
            }
        }

        StatusMessage = $"Loaded '{preset.Name}' ({group}). The selections are local to this simulator.";
    }

    [RelayCommand]
    private async Task DeleteSelectedPreset()
    {
        if (SelectedPreset is not { } preset)
        {
            StatusMessage = "Select a saved preset first.";
            return;
        }

        var fileName = GetPresetFileName(preset.Name, string.IsNullOrWhiteSpace(preset.Group) ? "Full" : preset.Group);
        var filePath = Path.Combine(GetPresetDirectory(), fileName);
        if (File.Exists(filePath))
            File.Delete(filePath);

        var deletedName = preset.Name;
        await LoadPresetsAsync();
        StatusMessage = $"Deleted local preset '{deletedName}'.";
    }

    [RelayCommand]
    private async Task ToggleFavorite()
    {
        if (SelectedAsset is not { } item)
        {
            StatusMessage = "Select a cosmetic before changing favorites.";
            return;
        }

        item.Favorite();
        OnPropertyChanged(nameof(FavoriteActionLabel));
        await RefreshVisibleItemsAsync();
        StatusMessage = item.IsFavorite
            ? $"'{item.CreationData.DisplayName}' added to favorites."
            : $"'{item.CreationData.DisplayName}' removed from favorites.";
    }

    [RelayCommand]
    private async Task ToggleArchiveSelectedAsset()
    {
        if (SelectedAsset is not { } item)
        {
            StatusMessage = "Select a cosmetic before archiving it.";
            return;
        }

        var id = GetStableAssetId(item);
        if (_archivedAssetIds.Add(id))
        {
            StatusMessage = $"'{item.CreationData.DisplayName}' moved to the local archive.";
        }
        else
        {
            _archivedAssetIds.Remove(id);
            StatusMessage = $"'{item.CreationData.DisplayName}' restored from the local archive.";
        }

        await SaveArchiveAsync();
        OnPropertyChanged(nameof(IsSelectedArchived));
        OnPropertyChanged(nameof(ArchiveActionLabel));
        OnPropertyChanged(nameof(FavoriteActionLabel));
        await RefreshVisibleItemsAsync();
    }

    [RelayCommand]
    private async Task Randomize()
    {
        var loader = AssetLoader.ActiveLoader;
        if (loader is null)
        {
            StatusMessage = "Choose a cosmetic category first.";
            return;
        }

        var candidates = GetVisibleSource();

        var favorites = candidates.Where(item => item.IsFavorite).ToArray();
        if (favorites.Length > 0)
            candidates = favorites;

        if (candidates.Length == 0)
        {
            StatusMessage = "There are no available items to randomize in this category.";
            return;
        }

        var choice = candidates[Random.Shared.Next(candidates.Length)];
        await SelectAssetAsync(choice);
        StatusMessage = $"Randomized {SelectedCategoryLabel}: {choice.CreationData.DisplayName}.";
    }

    [RelayCommand]
    private async Task AddSelectedEmoteToWheel()
    {
        if (SelectedAsset is not AssetItem item || item.CreationData.ExportType != EExportType.Emote)
        {
            StatusMessage = "Select an emote before adding it to the emote wheel.";
            return;
        }

        var path = GetStableAssetId(item);
        if (EmoteWheelItems.Any(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase)))
        {
            StatusMessage = "That emote is already assigned to the wheel.";
            return;
        }

        if (EmoteWheelItems.Count >= 6)
        {
            StatusMessage = "The first emote wheel holds up to six emotes.";
            return;
        }

        EmoteWheelItems.Add(new LockerEmoteWheelEntry
        {
            SlotNumber = EmoteWheelItems.Count + 1,
            Name = item.CreationData.DisplayName,
            Path = path
        });
        StatusMessage = $"Added '{item.CreationData.DisplayName}' to emote wheel slot {EmoteWheelItems.Count}.";
        await Task.CompletedTask;
    }

    [RelayCommand]
    private void RemoveLastEmoteFromWheel()
    {
        if (EmoteWheelItems.Count == 0)
        {
            StatusMessage = "The emote wheel is already empty.";
            return;
        }

        var removed = EmoteWheelItems[^1];
        EmoteWheelItems.RemoveAt(EmoteWheelItems.Count - 1);
        StatusMessage = $"Removed '{removed.Name}' from the emote wheel.";
    }

    [RelayCommand]
    private void ResetFilters()
    {
        _suppressSearchChange = true;
        SearchText = string.Empty;
        _suppressSearchChange = false;

        if (AssetLoader.ActiveLoader is { } loader)
            loader.SearchFilter = string.Empty;

        ActiveFilter = "All";
        AdvancedFilter = "Any";
        SortMode = "Season";
        DescendingSort = false;
        _visibleLimit = PageSize;
        TaskService.Run(async () => await RefreshVisibleItemsAsync());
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
        if (_observedLoader?.Filtered is INotifyCollectionChanged observedFiltered)
            observedFiltered.CollectionChanged -= OnFilteredItemsChanged;

        _observedLoader = loader;
        if (loader.Filtered is INotifyCollectionChanged filtered)
            filtered.CollectionChanged += OnFilteredItemsChanged;
    }

    private void OnFilteredItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        TaskService.Run(async () => await RefreshVisibleItemsAsync());
    }

    private async Task RefreshVisibleItemsAsync()
    {
        if (AssetLoader.ActiveLoader is null)
            return;

        BaseAssetItem[] page = [];

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            page = GetVisibleSource().Take(_visibleLimit).ToArray();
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

        loadedPresets = loadedPresets
            .OrderBy(preset => preset.Group, StringComparer.OrdinalIgnoreCase)
            .ThenBy(preset => preset.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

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

    private static string GetArchiveFilePath()
        => Path.Combine(App.DataFolder.FullName, "LockerArchivedAssets.json");

    private async Task LoadArchiveAsync()
    {
        var archivePath = GetArchiveFilePath();
        if (!File.Exists(archivePath))
            return;

        try
        {
            var json = await File.ReadAllTextAsync(archivePath);
            var ids = JsonConvert.DeserializeObject<string[]>(json) ?? [];
            _archivedAssetIds.Clear();
            foreach (var id in ids.Where(id => !string.IsNullOrWhiteSpace(id)))
                _archivedAssetIds.Add(id);
        }
        catch (Exception exception)
        {
            _archivedAssetIds.Clear();
            StatusMessage = $"The local archive could not be read: {exception.Message}";
        }
    }

    private async Task SaveArchiveAsync()
    {
        var archivePath = GetArchiveFilePath();
        Directory.CreateDirectory(Path.GetDirectoryName(archivePath)!);
        var temporaryPath = archivePath + ".tmp";
        var json = JsonConvert.SerializeObject(_archivedAssetIds.OrderBy(id => id).ToArray(), Formatting.Indented);
        await File.WriteAllTextAsync(temporaryPath, json);
        File.Move(temporaryPath, archivePath, overwrite: true);
    }

    private BaseAssetItem[] GetVisibleSource()
    {
        if (AssetLoader.ActiveLoader is not { } loader)
            return [];

        return loader.Filtered.Where(item =>
        {
            var isArchived = _archivedAssetIds.Contains(GetStableAssetId(item));
            var matchesPrimaryFilter = ActiveFilter switch
            {
                "Favorites" => item.IsFavorite && !isArchived,
                "Archived" => isArchived,
                _ => !isArchived
            };

            var matchesAdvancedFilter = AdvancedFilter switch
            {
                "Has Set" => item is AssetItem { SetName: { Length: > 0 } },
                "Has Series" => item is AssetItem { Series: not null },
                _ => true
            };

            return matchesPrimaryFilter && matchesAdvancedFilter;
        }).ToArray();
    }

    private static string BuildSelectedMetadata(AssetItem item)
    {
        var season = item.Season == AssetItem.INVALID_SEASON
            ? "Season unknown"
            : $"Season {item.Season}";
        var series = item.SeriesName;
        var setName = item.SetName;

        var details = new List<string> { item.Rarity.ToString(), season };
        if (!string.IsNullOrWhiteSpace(series))
            details.Add(series);
        if (!string.IsNullOrWhiteSpace(setName))
            details.Add(setName);

        return string.Join(" · ", details);
    }

    private static string GetStableAssetId(BaseAssetItem item)
        => item is AssetItem assetItem
            ? assetItem.CreationData.Object.GetPathName()
            : $"{item.CreationData.ExportType}:{item.CreationData.ID}";

    private void ApplySortOptions(AssetLoader loader)
    {
        loader.SortType = SortMode switch
        {
            "A-Z" => EAssetSortType.AZ,
            "Rarity" => EAssetSortType.Rarity,
            "Series" => EAssetSortType.Series,
            _ => EAssetSortType.Season
        };
        loader.DescendingSort = DescendingSort;
    }

    private void UpdateActiveLoaderSort()
    {
        if (AssetLoader.ActiveLoader is { } loader)
            ApplySortOptions(loader);
    }

    private void SetEquippedSlot(EExportType type, string? name, string? path)
    {
        var displayName = string.IsNullOrWhiteSpace(name) ? "None" : name;
        var slotLabel = Categories.FirstOrDefault(category => category.Type == type)?.Label ?? type.ToString();

        var existing = EquippedSlots.FirstOrDefault(slot => slot.Type == type);
        if (existing is not null)
            EquippedSlots.Remove(existing);

        if (!string.Equals(displayName, "None", StringComparison.OrdinalIgnoreCase))
            EquippedSlots.Add(new LockerEquippedSlot(type, slotLabel, displayName, path ?? string.Empty));

        switch (type)
        {
            case EExportType.Outfit:
                EquippedOutfit = displayName;
                _outfitPath = path ?? string.Empty;
                break;
            case EExportType.Backpack:
                EquippedBackBling = displayName;
                _backBlingPath = path ?? string.Empty;
                break;
            case EExportType.Pickaxe:
                EquippedPickaxe = displayName;
                _pickaxePath = path ?? string.Empty;
                break;
            case EExportType.Glider:
                EquippedGlider = displayName;
                _gliderPath = path ?? string.Empty;
                break;
            case EExportType.Emote:
                EquippedEmote = displayName;
                _emotePath = path ?? string.Empty;
                break;
        }
    }

    private void ClearEquippedGroup(string group)
    {
        foreach (var slot in EquippedSlots
                     .Where(slot => IsSlotInPresetGroup(slot.Type, group))
                     .ToArray())
        {
            EquippedSlots.Remove(slot);
            SetLegacySlotToNone(slot.Type);
        }

        if (group is "Full" or "Emotes")
        {
            EmoteWheelItems.Clear();
            EquippedEmote = "None";
            _emotePath = string.Empty;
        }
    }

    private void SetLegacySlotToNone(EExportType type)
    {
        switch (type)
        {
            case EExportType.Outfit:
                EquippedOutfit = "None";
                _outfitPath = string.Empty;
                break;
            case EExportType.Backpack:
                EquippedBackBling = "None";
                _backBlingPath = string.Empty;
                break;
            case EExportType.Pickaxe:
                EquippedPickaxe = "None";
                _pickaxePath = string.Empty;
                break;
            case EExportType.Glider:
                EquippedGlider = "None";
                _gliderPath = string.Empty;
                break;
            case EExportType.Emote:
                EquippedEmote = "None";
                _emotePath = string.Empty;
                break;
        }
    }

    private static bool IsSlotInPresetGroup(EExportType type, string group)
    {
        if (string.Equals(group, "Full", StringComparison.OrdinalIgnoreCase))
            return true;

        var typeGroup = type switch
        {
            EExportType.Outfit or EExportType.Backpack or EExportType.Pickaxe or EExportType.Glider
                or EExportType.Pet or EExportType.Toy or EExportType.SideKick or EExportType.Kicks => "Character",
            EExportType.Emote or EExportType.Emoticon or EExportType.Spray => "Emotes",
            EExportType.Banner or EExportType.LoadingScreen => "Lobby",
            EExportType.FestivalGuitar or EExportType.FestivalBass or EExportType.FestivalKeytar
                or EExportType.FestivalDrum or EExportType.FestivalMic => "Instruments",
            EExportType.Vehicle => "Cars",
            _ => "Other"
        };

        return string.Equals(typeGroup, group, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetPresetFileName(string name, string group)
    {
        var safeName = new string(name
            .Where(character => !Path.GetInvalidFileNameChars().Contains(character))
            .ToArray());
        if (string.IsNullOrWhiteSpace(safeName))
            safeName = "Preset";

        return string.Equals(group, "Full", StringComparison.OrdinalIgnoreCase)
            ? $"{safeName}.json"
            : $"{safeName}-{group}.json";
    }

    public override void OnApplicationExit()
    {
        if (_observedLoader?.Filtered is INotifyCollectionChanged observedFiltered)
            observedFiltered.CollectionChanged -= OnFilteredItemsChanged;
    }
}
