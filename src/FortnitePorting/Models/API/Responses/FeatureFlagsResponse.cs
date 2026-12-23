using Newtonsoft.Json;

namespace FortnitePorting.Models.API.Responses;

public class FeatureFlagsResponse
{
    [JsonProperty("flags")] public Dictionary<string, string> Flags { get; set; } = [];
}
