using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CUE4Parse.UE4.AssetRegistry.Objects;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Objects.Core.i18N;
using CUE4Parse.UE4.Objects.GameplayTags;
using DynamicData;
using DynamicData.Binding;
using FortnitePorting.Application;
using FortnitePorting.Extensions;
using FortnitePorting.Models.Assets.Asset;
using FortnitePorting.Models.Assets.Base;
using FortnitePorting.Models.Assets.Custom;
using FortnitePorting.Models.Assets.Filters;
using Material.Icons;
using ReactiveUI;
using Serilog;

namespace FortnitePorting.Models.Assets.Loading;

public partial class AssetLoader : ObservableObject
{
    public readonly EExportType Type;

    public string[] ClassNames = [];
    public string[] AllowNames = [];
    public string[] HideNames = [];
    public string[] DisallowedNames = [];
    public Func<ManuallyDefinedAsset[]>? ManuallyDefinedAssetsFactory;
    public CustomAsset[] CustomAssets = [];
    public bool LoadHiddenAssets;
    public bool HideRarity;
    public Func<AssetLoader, UObject, string, bool> HidePredicate = (loader, asset, name) => false;
    public Action<AssetLoader, UObject, string> AddStyleHandler = (loader, asset, name) => {};
    public string PlaceholderIconPath = "FortniteGame/Content/Global/Textures/Default/DefaultUI/T_Placeholder_Generic";
    public Func<UObject, string?> LowResIconHandler = GetLowResIconPath;
    public Func<UObject, string?> HighResIconHandler = GetHighResIconPath;
    public Func<UObject, string?> DisplayNameHandler = asset => asset.GetAnyOrDefault<FText?>("DisplayName", "ItemName")?.Text;
    public Func<UObject, string?> DescriptionHandler = asset => asset.GetAnyOrDefault<FText?>("Description", "ItemDescription")?.Text.TrimEnd();
    public Func<UObject, FGameplayTagContainer?> GameplayTagHandler = GetGameplayTags;
    
    public readonly ConcurrentBag<BaseAssetItem> AssetBag = [];
    public readonly ReadOnlyObservableCollection<BaseAssetItem> Filtered;
    public SourceCache<BaseAssetItem, Guid> Source = new(asset => asset.Id);
    public readonly ConcurrentDictionary<string, byte> FilteredAssetBag = [];
    public readonly ConcurrentDictionary<string, ConcurrentBag<string>> StyleDictionary = [];

    private List<FPartialAssetData> AssetDatas;

    private bool BeganLoading;
    private CancellationTokenSource _loadCts = new();

    public void Reset()
    {
        _loadCts.Cancel();
        _loadCts.Dispose();
        _loadCts = new CancellationTokenSource();

        BeganLoading = false;
        FinishedLoading = false;
        LoadedAssets = 0;
        TotalAssets = int.MaxValue;
        
        foreach (var item in Source.Items)
        {
            item.IconDisplayImage = null;
            item.BackgroundImage = null;
        }
        
        Source.Clear();
        FilteredAssetBag.Clear();
        StyleDictionary.Clear();
        SelectedAssetInfos.Clear();
    }
    
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PauseIcon))] private bool _isPaused = false;
    public MaterialIconKind PauseIcon => IsPaused ? MaterialIconKind.Play : MaterialIconKind.Pause;
    
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ExportIconsButtonLabel))]
    private ObservableCollection<BaseAssetInfo> _selectedAssetInfos = [];

    public string ExportIconsButtonLabel => SelectedAssetInfos.Count > 0
        ? $"Export {SelectedAssetInfos.Count} Icons"
        : "Export All Icons";
    
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LoadingPercentageText))] private int _loadedAssets;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LoadingPercentageText))] private int _totalAssets = int.MaxValue;
    [ObservableProperty] private bool _finishedLoading = false;
    
    public string LoadingStatus => $"Loading {Type.Description}";
    public string LoadingPercentageText => $"{(LoadedAssets == 0 && TotalAssets == 0 ? 0 : LoadedAssets * 100f / TotalAssets):N0}%";
    
    
    public readonly IObservable<SortExpressionComparer<BaseAssetItem>> AssetSort;

    [ObservableProperty] private EAssetSortType _sortType = EAssetSortType.None;
    
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SortIcon))] private bool _descendingSort = false;
    public MaterialIconKind SortIcon => DescendingSort ? MaterialIconKind.SortDescending : MaterialIconKind.SortAscending;
    
    public readonly IObservable<Func<BaseAssetItem, bool>> AssetFilter;
    [ObservableProperty] private string _searchFilter = string.Empty;
    [ObservableProperty] private bool _useRegex = false;
    
    private readonly SemaphoreSlim _pauseSemaphore = new(1, 1);
    
    private readonly Subject<Unit> _filterRefresh = new();
    
    [ObservableProperty] private ObservableCollection<FilterItem> _activeFilters = [];
    public List<FilterCategory> FilterCategories { get; } =
    [
        new("Application")
        {
            Filters = 
            [
                new FilterItem("Favorites", asset => asset.IsFavorite),
                new FilterItem("Hidden Items", asset => asset.CreationData.IsHidden)
            ]
        },
        new("Cosmetic")
        {
            Filters = 
            [
                new FilterItem("Battle Pass", asset => asset.CreationData.GameplayTags.ContainsAny("BattlePass")),
                new FilterItem("Item Shop", asset => asset.CreationData.GameplayTags.ContainsAny("ItemShop"))
            ],
            AllowedTypes = 
            [
                EExportType.Outfit,
                EExportType.Backpack,
                EExportType.Pickaxe,
                EExportType.Glider,
                EExportType.Pet,
                EExportType.Toy,
                EExportType.Emote,
                EExportType.Emoticon,
                EExportType.Spray,
                EExportType.LoadingScreen
            ]
        },
        new("Emote")
        {
            Filters = 
            [
                new FilterItem("Synced", asset => asset.CreationData.GameplayTags.ContainsAny("Synced")),
                new FilterItem("Traversal", asset => asset.CreationData.GameplayTags.ContainsAny("Traversal"))
            ],
            AllowedTypes = 
            [
                EExportType.Emote
            ]
        },
        new("Game")
        {
            Filters = 
            [
                new FilterItem("Battle Royale", asset => !(asset.CreationData.GameplayTags.ContainsAny("CampaignHero", "SaveTheWorld") 
                                                         || asset.CreationData.Object.GetPathName().Contains("SaveTheWorld", StringComparison.OrdinalIgnoreCase))),
                new FilterItem("Save The World", asset => asset.CreationData.GameplayTags.ContainsAny("CampaignHero", "SaveTheWorld") 
                                                           || asset.CreationData.Object.GetPathName().Contains("SaveTheWorld", StringComparison.OrdinalIgnoreCase))
            ],
            AllowedTypes = 
            [
                EExportType.Outfit,
                EExportType.Backpack,
                EExportType.Pickaxe,
                EExportType.Glider,
                EExportType.Banner,
                EExportType.LoadingScreen,
                EExportType.Item,
                EExportType.Resource,
                EExportType.Trap
            ]
        },
        new("Creative")
        {
            Filters = 
            [
                new FilterItem("Galleries", asset => asset.CreationData.GameplayTags.ContainsAny("Gallery")),
                new FilterItem("Prefabs", asset => asset.CreationData.GameplayTags.ContainsAny("Prefab")),
                new FilterItem("Devices", asset => asset.CreationData.GameplayTags.ContainsAny("Device")),
            ],
            AllowedTypes = 
            [
               EExportType.Prefab
            ]
        },
        new("Item")
        {
            Filters = 
            [
                new FilterItem("Weapons", asset => asset.CreationData.GameplayTags.ContainsAny("Weapon")),
                new FilterItem("Gadgets", asset => asset.CreationData.Object.ExportType.Equals("AthenaGadgetItemDefinition", StringComparison.OrdinalIgnoreCase)),
                new FilterItem("Melee", asset => asset.CreationData.GameplayTags.ContainsAny("Melee")),
                new FilterItem("Consumables", asset => asset.CreationData.GameplayTags.ContainsAny("Consume")),
                new FilterItem("Lego", asset => asset.CreationData.GameplayTags.ContainsAny("Juno")),
            ],
            AllowedTypes = 
            [
                EExportType.Item
            ]
        },
        new("Builds")
        {
            Filters = 
            [
                new FilterItem("Level 1", asset => asset.CreationData.DisplayName.Contains("L1")),
                new FilterItem("Level 2", asset => asset.CreationData.DisplayName.Contains("L2")),
                new FilterItem("Level 3", asset => asset.CreationData.DisplayName.Contains("L3"))
            ],
            AllowedTypes = 
            [
                EExportType.Build
            ]
        }
    ];

    public AssetLoader(EExportType exportType)
    {
        Type = exportType;

        if (Type.IsCosmetic)
            SortType = EAssetSortType.Season;
        
        AssetFilter = this
            .WhenAnyValue(
                loader => loader.SearchFilter, 
                loader => loader.ActiveFilters, 
                loader => loader.UseRegex,
                loader => loader.SortType
                )
            .Select(CreateAssetFilter)
            .Merge(_filterRefresh.Select(_ => CreateAssetFilter((SearchFilter, ActiveFilters, UseRegex, SortType))));
        
        AssetSort = this
            .WhenAnyValue(loader => loader.SortType, loader => loader.DescendingSort)
            .Select(CreateAssetSort);
        
        Source.Connect()
            .ObserveOn(RxApp.TaskpoolScheduler)
            .Filter(AssetFilter)
            .Sort(AssetSort)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Bind(out Filtered)
            .Subscribe();
    }

    public async Task Load()
    {
        if (BeganLoading) return;
        BeganLoading = true;

        var token = _loadCts.Token;

        AssetDatas = UEParse.AssetRegistry
            .Where(data => ClassNames.Contains(data.AssetClass.Text))
            .ToList();
        AssetDatas.RemoveAll(data => data.AssetName.Text.EndsWith("Random", StringComparison.OrdinalIgnoreCase));

        AssetDatas.RemoveAll(asset => DisallowedNames.Any(name => asset.PackageName.Text.Contains(name, StringComparison.OrdinalIgnoreCase)));
        
        if (AllowNames.Length > 0)
        {
            AssetDatas.RemoveAll(asset => !AllowNames.Any(name => asset.PackageName.Text.Contains(name, StringComparison.OrdinalIgnoreCase)));
        }

        if (!LoadHiddenAssets)
        {
            AssetDatas.RemoveAll(asset => HideNames.Any(name => asset.PackageName.Text.Contains(name, StringComparison.OrdinalIgnoreCase)) || asset.PackageName.Text.Contains("Placeholder", StringComparison.OrdinalIgnoreCase));
        }

        var manuallyDefinedAssets = ManuallyDefinedAssetsFactory?.Invoke() ?? [];
        TotalAssets = AssetDatas.Count + manuallyDefinedAssets.Length + CustomAssets.Length;

        var maxParallelLoads = Math.Max(2, Environment.ProcessorCount / 2);
        var progressUpdateInterval = Math.Max(1, TotalAssets / 500);
        var parallelLoaded = 0;

        await Parallel.ForEachAsync(AssetDatas, new ParallelOptions { MaxDegreeOfParallelism = maxParallelLoads },
            async (asset, ct) =>
            {
                if (token.IsCancellationRequested) return;
                await WaitIfPausedAsync();
                try
                {
                    await LoadAsset(asset);
                }
                catch (Exception e)
                {
                    Log.Error("{0}", e);
                }

                var loadedCount = Interlocked.Increment(ref parallelLoaded);
                if (loadedCount % progressUpdateInterval == 0)
                    LoadedAssets = loadedCount;
            });

        LoadedAssets = parallelLoaded;

        foreach (var manualAsset in manuallyDefinedAssets)
        {
            if (token.IsCancellationRequested) break;
            await WaitIfPausedAsync();
            try
            {
                await LoadAsset(manualAsset);
            }
            catch (Exception e)
            {
                Log.Error("{0}", e);
            }

            LoadedAssets++;
        }

        foreach (var customAsset in CustomAssets)
        {
            if (token.IsCancellationRequested) break;
            await WaitIfPausedAsync();
            try
            {
                await LoadAsset(customAsset);
            }
            catch (Exception e)
            {
                Log.Error("{0}", e);
            }

            LoadedAssets++;
        }

        if (token.IsCancellationRequested) return;

        Source.AddOrUpdate(AssetBag);
        AssetBag.Clear();
        LoadedAssets = TotalAssets;
        FinishedLoading = true;

        AssetDatas.Clear();
    }

    private async Task LoadAsset(FPartialAssetData data)
    {
        var asset = await UEParse.Provider.SafeLoadPackageObjectAsync(data.ObjectPath);
        if (asset is null) return;

        await LoadAsset(asset);
    }
    
    private async Task LoadAsset(UObject asset)
    {
        var displayName = DisplayNameHandler(asset);
        if (string.IsNullOrWhiteSpace(displayName)) displayName = asset.Name;
        
        AddStyleHandler(this, asset, displayName);
        
        var isHidden = HideNames.Any(name => asset.Name.Contains(name, StringComparison.OrdinalIgnoreCase)) || HidePredicate(this, asset, displayName);
        if (isHidden && !LoadHiddenAssets) return;

        var lowResIconPath = LowResIconHandler(asset);
        var highResIconPath = HighResIconHandler(asset);
        if (lowResIconPath is null && highResIconPath is null)
            lowResIconPath = PlaceholderIconPath;
        
        var args = new AssetItemCreationArgs
        {
            Object = asset,
            LowResIconPath = lowResIconPath,
            HighResIconPath = highResIconPath,
            ID = asset.Name,
            DisplayName = displayName,
            Description = DescriptionHandler(asset) ?? "No Description.",
            ExportType = Type,
            IsHidden = isHidden,
            HideRarity = HideRarity,
            GameplayTags = GameplayTagHandler(asset)
        };

        AssetBag.Add(new AssetItem(args));
    }
    
    private async Task LoadAsset(ManuallyDefinedAsset manualAsset)
    {
        var asset = await UEParse.Provider.SafeLoadPackageObjectAsync(manualAsset.AssetPath);
        if (asset is null) return;

        var args = new AssetItemCreationArgs
        {
            Object = asset,
            LowResIconPath = manualAsset.IconPath,
            IconAssetPath = manualAsset.IconAssetPath,
            ID = asset.Name,
            DisplayName = manualAsset.Name,
            Description = manualAsset.Description,
            ExportType = Type,
            HideRarity = HideRarity,
            GameplayTags = GameplayTagHandler(asset)
        };

        AssetBag.Add(new AssetItem(args));
    }
    
    private async Task LoadAsset(CustomAsset customAsset)
    {
        AssetBag.Add(new CustomAssetItem(customAsset, Type));
    }
    
    public static string? GetLowResIconPath(UObject asset)
    {
        return asset.GetDataListObjectPath("Icon")
               ?? asset.GetObjectPath("Icon", "SmallPreviewImage");
    }

    public static string? GetHighResIconPath(UObject asset)
    {
        return asset.GetDataListObjectPath("LargeIcon", "Icon")
               ?? asset.GetObjectPath("LargePreviewImage", "LargeIcon", "Icon");
    }

    public static string? GetIconPath(UObject asset)
    {
        return GetLowResIconPath(asset) ?? GetHighResIconPath(asset);
    }
    
    public static FGameplayTagContainer? GetGameplayTags(UObject asset)
    {
        return asset.GetDataListItem<FGameplayTagContainer?>("Tags")
               ?? asset.GetOrDefault<FGameplayTagContainer?>("GameplayTags");
    }
    
    public void UpdateFilterVisibility()
    {
        foreach (var category in FilterCategories)
        {
            category.IsVisible = category.AllowedTypes.Count == 0 || category.AllowedTypes.Contains(Type);
        }
    }

    public void UpdateFilters(FilterItem item, bool add)
    {
        if (add)
            ActiveFilters.Add(item);
        else
            ActiveFilters.Remove(item);
        
        _filterRefresh.OnNext(Unit.Default);
    }
    
    
    private async Task WaitIfPausedAsync()
    {
        if (IsPaused)
        {
            await _pauseSemaphore.WaitAsync();
            _pauseSemaphore.Release();
        }
    }

    public void Pause()
    {
        if (!IsPaused)
        {
            _pauseSemaphore.Wait();
            IsPaused = true;
        }
    }

    public void Unpause()
    {
        if (IsPaused)
        {
            IsPaused = false;
            _pauseSemaphore.Release();
        }
    }
    
    private static Func<BaseAssetItem, bool> CreateAssetFilter((string, ObservableCollection<FilterItem>, bool, EAssetSortType) values)
    {
        var (searchFilter, filters, useRegex, sortType) = values;
        return asset =>
        {
            if (asset is AssetItem assetItem)
            {
                // only use sort "filters" if we arent using any real filters
                if (string.IsNullOrWhiteSpace(searchFilter) && filters.Count == 0 && !useRegex)
                {
                    if (sortType is EAssetSortType.Series && assetItem.Series is null)
                        return false;
                }

                return assetItem.Match(searchFilter, useRegex)
                       && filters.All(x => x.Predicate.Invoke(assetItem))
                       && assetItem.CreationData.IsHidden == filters.Any(f => f.Title.Equals("Hidden Items"));
            }

            return asset.Match(searchFilter, useRegex);
        };
        
    }

    private static SortExpressionComparer<BaseAssetItem> CreateAssetSort((EAssetSortType, bool) values)
    {
        var (type, descending) = values;

        if (type is EAssetSortType.Season)
        {
            // keep invalid seasons at the bottom regardless of ascending/descending.
            var comparer = SortExpressionComparer<BaseAssetItem>.Ascending(asset =>
                asset is AssetItem { Season: AssetItem.INVALID_SEASON } ? 1 : 0);

            Func<BaseAssetItem, IComparable> seasonSort = asset =>
                asset is AssetItem assetItem
                    ? (assetItem.Season, assetItem.CreationData.ID)
                    : (0, asset.CreationData.ID);

            return descending
                ? comparer.ThenByDescending(seasonSort)
                : comparer.ThenByAscending(seasonSort);
        }

        Func<BaseAssetItem, IComparable> sort = type switch
        {
            EAssetSortType.AZ => asset => asset.CreationData.DisplayName,

            EAssetSortType.Rarity => asset =>
                asset is AssetItem assetItem
                    ? (assetItem.Rarity, assetItem.CreationData.DisplayName)
                    : (0, asset.CreationData.ID),
            
            EAssetSortType.Series => asset =>
                asset is AssetItem assetItem
                    ? (assetItem.Series?.DisplayName.Text ?? string.Empty, assetItem.CreationData.DisplayName)
                    : (0, asset.CreationData.ID),

            _ => asset => asset.CreationData.ID
        };
        
        return descending
            ? SortExpressionComparer<BaseAssetItem>.Descending(sort)
            : SortExpressionComparer<BaseAssetItem>.Ascending(sort);
    }
    
}