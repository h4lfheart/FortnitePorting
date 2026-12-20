using System.Collections.Generic;
using FortnitePorting.Services;
using ModelContextProtocol.Server;

namespace FortnitePorting.Models.Mcp.Sources;

public class StatusToolSource(
    CUE4ParseService ueParse,
    FilesService files,
    SettingsService settings) : McpToolSourceBase
{
    public override IEnumerable<McpServerTool> GetTools()
    {
        yield return McpServerTool.Create(
            () => JsonResult(new
            {
                version = Globals.VersionString,
                cue4parse = new
                {
                    isLoading = ueParse.IsLoading,
                    progress = ueParse.Progress,
                    status = ueParse.Status,
                    mountedFiles = ueParse.Provider?.Files.Count ?? 0,
                    assetRegistryCount = ueParse.AssetRegistry.Count
                },
                files = new
                {
                    isLoading = files.IsLoading,
                    loadedFiles = files.LoadedFiles,
                    totalFiles = files.TotalFiles,
                    percentage = files.LoadingPercentageText
                }
            }),
            new McpServerToolCreateOptions
            {
                Name = "status",
                Description = "Current status of Fortnite Porting."
            }
        );
    }
}
