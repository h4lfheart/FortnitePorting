using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FortnitePorting.Application;
using FortnitePorting.Framework;
using FortnitePorting.Models.Updates;
using FortnitePorting.Services;

namespace FortnitePorting.WindowModels;

[Transient]
public partial class UpdateWindowModel(UpdateService updates, AppService app) : WindowModelBase
{
    private readonly CancellationTokenSource _cancellation = new();

    [ObservableProperty] private string _status = "Downloading Update";
    [ObservableProperty] private string _version = string.Empty;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _progressText = string.Empty;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private bool _showContinue;

    public bool IsHandingOff { get; private set; }

    public override async Task Initialize()
    {
        Version = updates.Pending!.Version.GetDisplayString();

        var result = await updates.DownloadAsync(OnProgress, _cancellation.Token);
        if (_cancellation.IsCancellationRequested)
            return;

        if (result.StagedPath is null)
        {
            Fail(result.Error ?? "The update could not be applied.");
            return;
        }

        Status = "Installing Update";
        Progress = 100;
        ProgressText = string.Empty;
        switch (updates.TryLaunchUpdater(result.StagedPath))
        {
            case EUpdateLaunchResult.Launched:
                IsHandingOff = true;
                await TaskService.RunDispatcherAsync(app.Shutdown);
                return;
            case EUpdateLaunchResult.ElevationDeclined:
                await TaskService.RunDispatcherAsync(() =>
                {
                    NotifyClosing();
                    Window.Close();
                });
                return;
            default:
                Fail("The update could not be applied.");
                return;
        }
    }

    private void Fail(string message)
    {
        TaskService.RunDispatcher(() =>
        {
            Status = "Update Failed";
            Error = message;
            Progress = 0;
            ProgressText = string.Empty;
            ShowContinue = true;
        });
    }

    public void NotifyClosing()
    {
        if (IsHandingOff || _cancellation.IsCancellationRequested)
            return;

        _cancellation.Cancel();
        app.ShowMainWindow();
    }

    [RelayCommand]
    public void Continue()
    {
        NotifyClosing();
        Window.Close();
    }

    private void OnProgress(UpdateDownloadProgress progress)
    {
        TaskService.RunDispatcher(() =>
        {
            if (progress.TotalBytes is { } totalBytes and > 0)
            {
                Progress = Math.Clamp(progress.BytesRead * 100d / totalBytes, 0, 100);
                ProgressText = $"{progress.BytesRead.FormatBytes()} / {totalBytes.FormatBytes()}";
                return;
            }

            Progress = 0;
            ProgressText = progress.BytesRead.FormatBytes();
        });
    }
}
