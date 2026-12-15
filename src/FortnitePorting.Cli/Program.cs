using System.Collections.Concurrent;
using System.CommandLine;
using CUE4Parse.UE4.Assets.Exports;
using FortnitePorting.CUE4Parse.Extensions;
using FortnitePorting.Exporting;
using FortnitePorting.Exporting.Models;
using FortnitePorting.Models;
using FortnitePorting.Models.Export;
using FortnitePorting.Services;
using Newtonsoft.Json;
using Serilog;
using Serilog.Events;

namespace FortnitePorting.Cli;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var settingsOption = new Option<FileInfo>("--settings")
        {
            Description = "Fortnite Porting's settings file, for the installation and export settings",
            DefaultValueFactory = _ => AppFolders.SettingsFile,
            Recursive = true
        };
        var verboseOption = new Option<bool>("--verbose") { Description = "Log everything, not only warnings and errors", Recursive = true };

        var searchOption = new Option<string?>("--search") { Description = "Only the outfits whose id or name contains this" };
        var outfitsCommand = new Command("outfits", "Each outfit's id, name and styles (Channel=Style)") { searchOption };
        outfitsCommand.SetAction((result, _) => Run(result.GetValue(verboseOption), () => ListOutfitsAsync(result.GetValue(settingsOption)!, result.GetValue(searchOption))));

        var idArgument = new Argument<string>("id") { Description = "The outfit's id, e.g. Character_PlantStand" };
        var styleOption = new Option<string[]>("--style") { Description = "A style as Channel=Style, e.g. Progressive=Stage2; a channel left out gets its first style" };
        var targetOption = new Option<EExportLocation>("--to") { Description = "Blender, Unreal or AssetsFolder", DefaultValueFactory = _ => EExportLocation.Blender };
        var jsonOption = new Option<FileInfo?>("--json") { Description = "Write the data the plugin would get to this file instead of sending it" };
        var exportCommand = new Command("export", "Export one outfit") { idArgument, styleOption, targetOption, jsonOption };
        exportCommand.SetAction((result, cancellationToken) => Run(result.GetValue(verboseOption), () => ExportOutfitAsync(
            result.GetValue(settingsOption)!,
            result.GetValue(idArgument)!,
            result.GetValue(styleOption) ?? [],
            result.GetValue(targetOption),
            result.GetValue(jsonOption),
            cancellationToken)));

        var root = new RootCommand("Fortnite Porting without the GUI")
        {
            settingsOption,
            verboseOption,
            new Command("list", "List assets") { outfitsCommand },
            exportCommand
        };

        return await root.Parse(args).InvokeAsync();
    }

    private static async Task<int> Run(bool verbose, Func<Task> action)
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Is(verbose ? LogEventLevel.Verbose : LogEventLevel.Warning)
            .WriteTo.Console(standardErrorFromLevel: LogEventLevel.Verbose)
            .CreateLogger();

        try
        {
            await action();
            return 0;
        }
        catch (OperationCanceledException)
        {
            Log.Error("Cancelled");
            return 130;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or NotSupportedException or HttpRequestException or JsonException)
        {
            Log.Error("{Message}", e.Message);
            return 1;
        }
        finally
        {
            await Log.CloseAndFlushAsync();
        }
    }

    private static async Task ListOutfitsAsync(FileInfo settingsFile, string? search)
    {
        using var files = await GameFiles.LoadAsync(CliSettings.Load(settingsFile));
        var outfits = new ConcurrentBag<(UObject Asset, string Name)>();
        await Parallel.ForEachAsync(RegistryFilter.Outfits.Apply(files.AssetRegistry),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) },
            async (entry, _) =>
            {
                if (await files.Provider.SafeLoadPackageObjectAsync(entry.ObjectPath) is { } asset)
                    outfits.Add((asset, DisplayName(asset)));
            });

        foreach (var (asset, name) in outfits.OrderBy(outfit => outfit.Asset.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (search is not null && !asset.Name.Contains(search, StringComparison.OrdinalIgnoreCase) && !name.Contains(search, StringComparison.OrdinalIgnoreCase))
                continue;

            var styles = Styles.Of(asset).Select(channel => channel.Options.Length > 0
                ? $"{channel.Key}={string.Join("|", channel.Options.Select(option => $"{option.Key} ({option.Name})"))}"
                : $"{channel.Key}=(can't be chosen yet)");
            Console.WriteLine($"{asset.Name}\t{name}\t{string.Join("; ", styles)}");
        }
    }

    private static async Task ExportOutfitAsync(FileInfo settingsFile, string id, string[] styleArguments, EExportLocation location, FileInfo? jsonFile, CancellationToken cancellationToken)
    {
        if (location is EExportLocation.CustomFolder)
            throw new ArgumentException("--to CustomFolder needs the app's folder picker: use AssetsFolder");

        var chosenStyles = styleArguments
            .Select(style => style.Split('=', 2))
            .ToDictionary(
                parts => parts.Length == 2 ? parts[0] : throw new ArgumentException($"A style is Channel=Style, not {string.Join('=', parts)}"),
                parts => parts[1],
                StringComparer.OrdinalIgnoreCase);

        var settings = CliSettings.Load(settingsFile);
        using var files = await GameFiles.LoadAsync(settings);
        var entry = RegistryFilter.Outfits.Apply(files.AssetRegistry).FirstOrDefault(data => data.AssetName.Text.Equals(id, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException($"No outfit {id}: see list outfits");
        var asset = await files.Provider.SafeLoadPackageObjectAsync(entry.ObjectPath)
                    ?? throw new InvalidOperationException($"Failed to load {entry.ObjectPath}");
        var styles = Styles.Select(Styles.Of(asset), chosenStyles);

        using var meta = new ExportDataMeta
        {
            Version = FPVersion.FromEntryAssembly().GetDisplayString(),
            ExportLocation = location,
            AssetsRoot = settings.AssetsRoot,
            Settings = settings.CreateExportSettings(location),
            Provider = files
        };
        await using var _ = cancellationToken.Register(meta.Cancel);

        var session = new ExportSession(meta);
        var data = await session.RunAsync([session.CreateExport(DisplayName(asset), asset, EExportType.Outfit, styles)]);
        meta.CancellationToken.ThrowIfCancellationRequested();

        if (location.IsFolder && jsonFile is null)
        {
            Console.WriteLine(meta.AssetsRoot);
            return;
        }

        var payload = data.ToPluginPayload(settings.PluginSettings(location));
        if (jsonFile is not null)
        {
            await File.WriteAllTextAsync(jsonFile.FullName, JsonConvert.SerializeObject(payload), cancellationToken);
            Console.WriteLine(jsonFile.FullName);
            return;
        }

        using var client = new ExportClient(location.ServerType);
        if (!await client.IsRunning())
            throw new InvalidOperationException($"The {location} plugin isn't listening on port {(int) location.ServerType}: start {location} with the Fortnite Porting plugin first.");

        await client.SendDataAsync(payload, EExportCommandType.Data);
    }

    private static string DisplayName(UObject asset) => asset.GetDisplayName() is { Length: > 0 } name ? name : asset.Name;
}
