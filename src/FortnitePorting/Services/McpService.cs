using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAvalonia.UI.Controls;
using FortnitePorting.Models.Mcp.Sources;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Serilog;
using Shiny.Net.HttpServer;
using Shiny.Net.HttpServer.Mcp;

namespace FortnitePorting.Services;

public partial class McpService(SettingsService settings, InfoService info, IEnumerable<IMcpToolSource> sources) : ObservableObject, IService
{
    private const int MinPort = 1024;
    private const int MaxPort = 65535;
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(2);

    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly McpServerTool[] _tools = [..sources.SelectMany(source => source.GetTools())];
    
    private HttpServer? _server;
    private int _listeningPort;

    [ObservableProperty] private bool _isListening;
    [ObservableProperty] private string _endpoint = string.Empty;

    public void Sync() => TaskService.Run(SyncAsync);

    public async Task SyncAsync()
    {
        await _syncLock.WaitAsync();
        try
        {
            if (!settings.Mcp.IsEnabled)
            {
                await StopCoreAsync();
                return;
            }

            var port = Math.Clamp(settings.Mcp.Port, MinPort, MaxPort);
            if (_server is not null && _listeningPort == port)
                return;

            await StopCoreAsync();
            await StartCoreAsync(port);
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public void Stop()
    {
        TaskService.Run(async () => await StopAsync()).Wait(TimeSpan.FromSeconds(3));
    }

    public async Task StopAsync()
    {
        await _syncLock.WaitAsync();
        try
        {
            await StopCoreAsync();
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task StartCoreAsync(int port)
    {
        try
        {
            var tools = new McpServerPrimitiveCollection<McpServerTool>();
            foreach (var tool in _tools)
                tools.Add(tool);

            var builder = HttpServer.CreateBuilder();
            builder.Configure(options => options.Listen(IPAddress.Loopback, port));
            builder.Services
                .AddMcpServer(options =>
                {
                    options.ServerInfo = new Implementation
                    {
                        Name = Globals.ApplicationTag,
                        Version = Globals.VersionString
                    };
                    options.ToolCollection = tools;
                })
                .WithHttpTransport(options => options.Stateless = true);

            var server = builder.Build();
            server.MapMcp();
            
            await server.StartAsync();

            _server = server;
            _listeningPort = port;
            
            await SetStateAsync(true, $"http://127.0.0.1:{port}/mcp");
            
            Log.Information("MCP server listening on {Endpoint}", Endpoint);
        }
        catch (Exception e)
        {
            await StopCoreAsync();
            Log.Error(e, "Failed to start MCP server on port {Port}", port);
            info.Message("MCP Server", e.Message, InfoBarSeverity.Error, autoClose: false);
        }
    }

    private async Task StopCoreAsync()
    {
        if (_server is not { } server)
            return;

        _server = null;
        _listeningPort = 0;
        await SetStateAsync(false, string.Empty);

        try
        {
            using var cts = new CancellationTokenSource(ShutdownTimeout);
            await server.StopAsync(cts.Token);
        }
        catch (Exception e)
        {
            Log.Warning(e, "MCP server stop timed out or failed");
            return;
        }

        Log.Information("MCP server stopped");
    }

    private async Task SetStateAsync(bool listening, string endpoint)
    {
        await TaskService.RunDispatcherAsync(() =>
        {
            IsListening = listening;
            Endpoint = endpoint;
        });
    }
}
