using System.ComponentModel;
using System.Diagnostics;
using Serilog;
using FortnitePorting.Shared.Extensions;
using FortnitePorting.Updater.Models;

namespace FortnitePorting.Updater;

internal static class ExecutableSwap
{
    public static int Execute(SwapRequest request)
    {
        var source = Path.GetFullPath(request.Source);
        var target = Path.GetFullPath(request.Target);

        if (!File.Exists(source))
        {
            Log.Error("Staged executable is missing: {Source}", source);
            return 1;
        }

        WaitForProcess(request.Pid);

        var previous = target + ".old";
        if (!TryRename(target, previous, out var renameError))
        {
            Log.Error(renameError, "Failed to rename {Target}", target);
            return 1;
        }

        if (!TryCopy(source, target, out var copyError))
        {
            Log.Error(copyError, "Failed to write {Target}", target);
            TryRestore(target, previous);
            return 1;
        }

        if (!TryStart(target, request.Elevated))
        {
            Log.Error("Could not start {Target}", target);
            return 1;
        }

        FileSystemExtensions.TryDeleteFile(previous);
        FileSystemExtensions.TryDeleteFile(source);
        return 0;
    }

    private static void WaitForProcess(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.WaitForExit();
        }
        catch (ArgumentException)
        {
            // ignored
        }
    }

    private static bool TryRename(string target, string previous, out Exception? error)
    {
        return TryWithAttempts(() =>
        {
            if (File.Exists(previous))
                File.Delete(previous);

            File.Move(target, previous);
        }, out error);
    }

    private static bool TryCopy(string source, string target, out Exception? error)
    {
        return TryWithAttempts(() => File.Copy(source, target, overwrite: true), out error);
    }

    private static void TryRestore(string target, string previous)
    {
        TryWithAttempts(() =>
        {
            if (File.Exists(target))
                File.Delete(target);

            if (File.Exists(previous))
                File.Move(previous, target);
        });
    }

    private static bool TryStart(string target, bool elevated)
    {
        return TryWithAttempts(() =>
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = elevated ? "explorer.exe" : target,
                Arguments = elevated ? $"\"{target}\"" : string.Empty,
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(target) ?? Environment.CurrentDirectory
            });
        });
    }

    private static bool TryWithAttempts(Action action, out Exception? error, int attempts = 30, int delayMilliseconds = 500)
    {
        error = null;

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
            {
                error = exception;
                Thread.Sleep(delayMilliseconds);
            }
        }

        return false;
    }

    private static bool TryWithAttempts(Action action, int attempts = 30, int delayMilliseconds = 500)
        => TryWithAttempts(action, out _, attempts, delayMilliseconds);
}
