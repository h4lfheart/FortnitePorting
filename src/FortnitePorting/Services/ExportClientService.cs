using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Compression;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AvaloniaEdit.Utils;
using CUE4Parse.Utils;
using FortnitePorting.Models.Export;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ZstdSharp;

namespace FortnitePorting.Services;

public class ExportClientService : IService
{
    private Dictionary<EExportServerType, ExportClient> _clients = [];

    public ExportClientService()
    {
        foreach (var serverType in Enum.GetValues<EExportServerType>())
        {
            if (serverType is EExportServerType.None) continue;

            var client = new ExportClient(serverType);
            client.MessageReceived += (commandType, jsonData) => HandleReceivedMessage(serverType, commandType, jsonData);
            _clients[serverType] = client;
        }
    }

    private static void HandleReceivedMessage(EExportServerType serverType, EExportCommandType commandType, string jsonData)
    {
        switch (commandType)
        {
            case EExportCommandType.Message:
                var message = JsonConvert.DeserializeObject<string>(jsonData) ?? string.Empty;
                Info.Message($"{serverType.Description} Server", message);
                break;
            case EExportCommandType.Dialog:
                var dialogMessage = JsonConvert.DeserializeObject<string>(jsonData) ?? string.Empty;
                Info.Dialog($"{serverType.Description} Plugin", dialogMessage);
                break;
            case EExportCommandType.DragDropRequest:
                if (JObject.Parse(jsonData).TryGetValue("paths", out var token)
                    && token.ToArray() is { } paths)
                {
                    TaskService.Run(async () =>
                    {
                        var loadedObjects = paths
                            .Select(path => UEParse.Provider.SafeLoadPackageObject(path.Value<string>()!.SubstringBeforeLast(".")))
                            .Where(asset => asset is not null);
                        var location = serverType.LocationType;
                        await Exporter.Export(
                            loadedObjects!,
                            AppSettings.ExportSettings.CreateExportMeta(location));
                    });
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(commandType), commandType, null);
        }
    }

    public async Task DiscoverAsync()
    {
        await Task.WhenAll(_clients.Values.Select(client => client.IsRunning()));
    }

    public async Task<bool> IsRunning(EExportServerType serverType)
    {
        return _clients.TryGetValue(serverType, out var client) && await client.IsRunning();
    }

    public async Task<bool> WaitUntilRunningAsync(
        EExportServerType serverType,
        TimeSpan timeout,
        TimeSpan pollInterval,
        CancellationToken cancellationToken = default,
        Action? whileWaiting = null)
    {
        if (!_clients.TryGetValue(serverType, out _))
            return false;

        try
        {
            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.Elapsed < timeout)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (await IsRunning(serverType))
                    return true;

                whileWaiting?.Invoke();
                await Task.Delay(pollInterval, cancellationToken);
            }

            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public async Task SendExportAsync<T>(EExportServerType serverType, T data)
    {
        if (_clients.TryGetValue(serverType, out var client))
        {
            await client.SendDataAsync(data, EExportCommandType.Data);
        }
    }

    public async Task SendMessageAsync(EExportServerType serverType, string message)
    {
        if (_clients.TryGetValue(serverType, out var client))
        {
            await client.SendDataAsync(message, EExportCommandType.Message);
        }
    }
}