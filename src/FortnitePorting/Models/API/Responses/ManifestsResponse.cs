using Newtonsoft.Json;

namespace FortnitePorting.Models.API.Responses;

public class ManifestsResponse
{
    [JsonProperty("live")] public ManifestEntry? Live { get; private set; }
    [JsonProperty("studio")] public ManifestEntry? Studio { get; private set; }
}

public class ManifestEntry
{
    [JsonProperty("name")] public string Name { get; private set; }
    [JsonProperty("version")] public string Version { get; private set; }
    [JsonProperty("url")] public string Url { get; private set; }
}
