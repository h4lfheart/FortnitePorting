using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FortnitePorting.Framework;
using FortnitePorting.Models.API.Responses;
using FortnitePorting.Models.Clipboard;
using FortnitePorting.Models.Wrapped;
using FortnitePorting.Services;
using ReactiveUI;
using Serilog;
using SkiaSharp;

namespace FortnitePorting.ViewModels.Wrapped;

public partial class WrappedShareViewModel : ViewModelBase
{
    private readonly WrappedViewModel _wrapped;
    private readonly APIService _api;
    private readonly AssetLoaderService _assetLoading;
    private readonly CUE4ParseService _ueParse;
    private readonly SupabaseService _supabase;
    private readonly AppService _app;
    private readonly InfoService _info;

    [ObservableProperty] private bool _isRenderingCard;
    [ObservableProperty] private Bitmap? _recapCardBitmap;

    public WrappedShareViewModel(
        WrappedViewModel wrapped,
        APIService api,
        AssetLoaderService assetLoading,
        CUE4ParseService ueParse,
        SupabaseService supabase,
        AppService app,
        InfoService info)
    {
        _wrapped = wrapped;
        _api = api;
        _assetLoading = assetLoading;
        _ueParse = ueParse;
        _supabase = supabase;
        _app = app;
        _info = info;

        wrapped.WhenAnyValue(x => x.Response)
            .Subscribe(response =>
            {
                RecapCardBitmap = null;

                if (response is not null)
                    TaskService.Run(GenerateAsync);
            });
    }

    public async Task GenerateAsync()
    {
        if (IsRenderingCard || _wrapped.Response is not { } response) return;

        IsRenderingCard = true;
        try
        {
            using var avatarBitmap = await LoadAvatarAsync();
            var topAsset = await LoadTopAssetAsync(response);

            var cardData = new WrappedCardData
            (
                response.Year,
                _supabase.UserInfo?.DisplayName ?? "Anonymous",
                _supabase.UserInfo?.UserName ?? string.Empty,
                avatarBitmap,
                response.Volume.TotalAssetsExported,
                topAsset
            );

            var pngBytes = WrappedCardRenderer.RenderPng(cardData);
            using var stream = new MemoryStream(pngBytes);
            var preview = new Bitmap(stream);
            await TaskService.RunDispatcherAsync(() => RecapCardBitmap = preview);
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to render Wrapped recap card");
        }
        finally
        {
            IsRenderingCard = false;
        }
    }

    private async Task<WrappedTopAssetItem?> LoadTopAssetAsync(WrappedResponse response)
    {
        if (response.TopAssets.FirstOrDefault() is not { } first) return null;

        var topAsset = new WrappedTopAssetItem(1, first.Path, first.Count);
        await topAsset.LoadAsync(_assetLoading, _ueParse);
        return topAsset;
    }

    private async Task<SKBitmap?> LoadAvatarAsync()
    {
        var avatarUrl = _supabase.UserInfo?.AvatarUrl;
        if (string.IsNullOrWhiteSpace(avatarUrl)) return null;

        try
        {
            var bytes = await _api.GetBytesAsync(avatarUrl);
            return bytes is { Length: > 0 } ? SKBitmap.Decode(bytes) : null;
        }
        catch (Exception e)
        {
            Log.Debug(e, "Failed to download avatar for Wrapped card");
            return null;
        }
    }

    [RelayCommand]
    public async Task SaveRecapCard()
    {
        if (RecapCardBitmap is null)
            await GenerateAsync();

        if (RecapCardBitmap is null) return;

        var year = _wrapped.Response?.Year ?? DateTime.UtcNow.Year;
        var savePath = await _app.SaveFileDialog($"FortnitePorting-Wrapped-{year}.png", FilePickerFileTypes.ImagePng);
        if (string.IsNullOrWhiteSpace(savePath)) return;

        RecapCardBitmap.Save(savePath);
        _info.Message("Saved Recap Card", $"Saved to {Path.GetFileName(savePath)}");
    }

    [RelayCommand]
    public async Task CopyRecapCard()
    {
        if (RecapCardBitmap is null)
            await GenerateAsync();

        if (RecapCardBitmap is null) return;

        using var clipboard = new AvaloniaClipboardHandle();
        await clipboard.OpenAsync();
        clipboard.SetImage(RecapCardBitmap);
        _info.Message("Clipboard", "Copied recap image to the clipboard!");
    }
}
