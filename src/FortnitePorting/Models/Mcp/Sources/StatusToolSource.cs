using System.Collections.Generic;
using ModelContextProtocol.Server;
using Newtonsoft.Json;

namespace FortnitePorting.Models.Mcp.Sources;

public class StatusToolSource : IMcpToolSource
{
    public IEnumerable<McpServerTool> GetTools()
    {
        yield return McpServerTool.Create(
            static () => JsonConvert.SerializeObject(new
            {
                version = Globals.VersionString
            }, Formatting.Indented),
            new McpServerToolCreateOptions
            {
                Name = "status",
                Description = "The current status of Fortnite Porting."
            }
        );
    }
}
