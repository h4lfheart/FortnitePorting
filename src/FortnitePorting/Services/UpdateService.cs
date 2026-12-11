using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using Serilog;
using FortnitePorting.Models.API.Responses;
using FortnitePorting.Models.Updates;

namespace FortnitePorting.Services;

public class UpdateService(APIService api) : IService
{
    public const string UPDATER_RESOURCE_NAME = "FortnitePorting.Updater.exe";

    // Win32 ERROR_CANCELLED — user declined the UAC elevation prompt.
    private const int ElevationCancelled = 1223;
    private const string StagedExecutableName = "FortnitePorting.exe";
    private const string DownloadFailedMessage = "The update could not be downloaded.";

    public RepositoryVersion? Pending { get; private set; }

    private string UpdatesDirectory => Path.Combine(App.ApplicationDataFolder.FullName, "Updates");

    public async Task<bool> CheckForUpdateAsync()
    {
        Pending = null;

        var repository = await api.FortnitePorting.Repository();
        var newest = repository?.Versions.MaxBy(version => version.UploadTime);
        if (newest is null || newest.Version <= Globals.Version)
            return false;

        Pending = newest;
        Log.Information("Update {Version} is available", newest.Version.GetDisplayString());
        return true;
    }

    public async Task<UpdateDownloadResult> DownloadAsync(Action<UpdateDownloadProgress> progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(UpdatesDirectory);

        var stagedPath = Path.Combine(UpdatesDirectory, StagedExecutableName);
        var partialPath = stagedPath + ".partial";

        try
        {
            var downloaded = await api.DownloadFileAsync(
                Pending!.ExecutableURL,
                partialPath,
                (bytesRead, totalBytes) => progress(new UpdateDownloadProgress(bytesRead, totalBytes)),
                cancellationToken);

            if (downloaded is null)
            {
                FileSystemExtensions.TryDeleteFile(partialPath);
                return new UpdateDownloadResult { Error = DownloadFailedMessage };
            }

            File.Move(partialPath, stagedPath, overwrite: true);
            return new UpdateDownloadResult { StagedPath = stagedPath };
        }
        catch (OperationCanceledException)
        {
            FileSystemExtensions.TryDeleteFile(partialPath);
            return new UpdateDownloadResult();
        }
        catch (Exception exception)
        {
            FileSystemExtensions.TryDeleteFile(partialPath);
            Log.Error(exception, "Failed to download update {Version}", Pending!.Version.GetDisplayString());
            return new UpdateDownloadResult { Error = DownloadFailedMessage };
        }
    }

    public EUpdateLaunchResult TryLaunchUpdater(string stagedPath)
    {
        if (Environment.ProcessPath is not { } target)
            return EUpdateLaunchResult.Failed;

        var helper = ExtractHelper();
        if (helper is null)
            return EUpdateLaunchResult.Failed;

        var elevate = !CanReplaceExecutable(target);
        try
        {
            var start = new ProcessStartInfo
            {
                FileName = helper,
                Arguments = $"--pid {Environment.ProcessId} --source \"{stagedPath}\" --target \"{target}\""
                    + (elevate ? " --elevated" : string.Empty),
                UseShellExecute = true
            };

            if (elevate)
                start.Verb = "runas";

            Process.Start(start);
            return EUpdateLaunchResult.Launched;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == ElevationCancelled)
        {
            Log.Information("Update elevation was declined");
            return EUpdateLaunchResult.ElevationDeclined;
        }
        catch (Exception exception)
        {
            Log.Error(exception, "Failed to start the updater");
            return EUpdateLaunchResult.Failed;
        }
    }

    private static bool CanReplaceExecutable(string targetPath)
    {
        var directory = Path.GetDirectoryName(targetPath);
        return !string.IsNullOrEmpty(directory) && FileSystemExtensions.CanWriteToDirectory(directory);
    }

    private string? ExtractHelper()
    {
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(UPDATER_RESOURCE_NAME);
        if (resource is null)
        {
            Log.Error("Updater executable is not embedded in the application binary");
            return null;
        }

        var destination = Path.Combine(App.DataFolder.FullName, UPDATER_RESOURCE_NAME);
        if (FileSystemExtensions.TryWriteFile(resource, destination))
            return destination;

        Log.Error("Failed to extract the updater");
        return null;
    }
}
