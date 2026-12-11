using System.Collections.Generic;
using ModelContextProtocol.Server;

namespace FortnitePorting.Models.Mcp.Sources;

public interface IMcpToolSource
{
    IEnumerable<McpServerTool> GetTools();
}
