using System.Collections.Generic;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Newtonsoft.Json;

namespace FortnitePorting.Models.Mcp.Sources;

public abstract class McpToolSourceBase : IMcpToolSource
{
    protected const int DefaultLimit = 50;
    protected const int MaxLimit = 500;
    protected const int DefaultMaxChars = 60000;
    protected const int MaxAllowedChars = 250000;

    public abstract IEnumerable<McpServerTool> GetTools();

    protected static CallToolResult JsonResult(object value)
    {
        return new CallToolResult
        {
            Content =
            [
                new TextContentBlock { Text = JsonConvert.SerializeObject(value, Formatting.Indented) }
            ]
        };
    }

    protected static CallToolResult ErrorResult(string message)
    {
        return new CallToolResult
        {
            IsError = true,
            Content =
            [
                new TextContentBlock { Text = message }
            ]
        };
    }
}
