using System;
using Newtonsoft.Json;

namespace FortnitePorting.Models.API.Responses;

public class BroadcastResponse
{
    [JsonProperty("entries")] public BroadcastResponseEntry[] Entries { get; set; }
}

public class BroadcastResponseEntry
{
    [JsonProperty("id")] public Guid Id { get; set; }
    [JsonProperty("title")] public string Title { get; set; }
    [JsonProperty("description")] public string Description { get; set; }
    [JsonProperty("timestamp")] public DateTime Timestamp { get; set; }
    [JsonProperty("minVersion")] public FPVersion? MinVersion { get; set; }
    [JsonProperty("maxVersion")] public FPVersion? MaxVersion { get; set; }
    [JsonProperty("permanent")] public bool Permanent { get; set; }
}