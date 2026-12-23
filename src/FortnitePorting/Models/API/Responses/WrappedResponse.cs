using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace FortnitePorting.Models.API.Responses;

public class WrappedResponse
{
    [JsonProperty("year")] public int Year { get; set; }
    [JsonProperty("volume")] public WrappedVolumeStats Volume { get; set; } = new();
    [JsonProperty("time")] public WrappedTimeStats Time { get; set; } = new();
    [JsonProperty("topAssets")] public List<WrappedTopAsset> TopAssets { get; set; } = [];
    [JsonProperty("totalErrors")] public long TotalErrors { get; set; }
}

public class WrappedVolumeStats
{
    [JsonProperty("totalAssetsExported")] public long TotalAssetsExported { get; set; }
    [JsonProperty("totalExportBatches")] public long TotalExportBatches { get; set; }
    [JsonProperty("uniqueAssetsExported")] public long UniqueAssetsExported { get; set; }
    [JsonProperty("avgAssetsPerExport")] public decimal AvgAssetsPerExport { get; set; }
    [JsonProperty("biggestExport")] public WrappedBiggestExport? BiggestExport { get; set; }
    [JsonProperty("totalLogins")] public long TotalLogins { get; set; }
    [JsonProperty("activeDays")] public long ActiveDays { get; set; }
}

public class WrappedBiggestExport
{
    [JsonProperty("assetCount")] public int AssetCount { get; set; }
    [JsonProperty("timestamp")] public DateTime Timestamp { get; set; }
}

public class WrappedTimeStats
{
    [JsonProperty("busiestMonth")] public int? BusiestMonth { get; set; }
    [JsonProperty("busiestDay")] public DateOnly? BusiestDay { get; set; }
    [JsonProperty("peakDayOfWeek")] public string? PeakDayOfWeek { get; set; }
    [JsonProperty("peakHourUtc")] public int? PeakHourUtc { get; set; }
    [JsonProperty("longestStreakDays")] public int LongestStreakDays { get; set; }
    [JsonProperty("firstExportAt")] public DateTime? FirstExportAt { get; set; }
    [JsonProperty("lastExportAt")] public DateTime? LastExportAt { get; set; }
    [JsonProperty("monthlyActivity")] public List<WrappedMonthActivity> MonthlyActivity { get; set; } = [];
}

public class WrappedMonthActivity
{
    [JsonProperty("month")] public int Month { get; set; }
    [JsonProperty("assetsExported")] public long AssetsExported { get; set; }
    [JsonProperty("exportBatches")] public long ExportBatches { get; set; }
}

public class WrappedTopAsset
{
    [JsonProperty("path")] public string Path { get; set; } = string.Empty;
    [JsonProperty("count")] public long Count { get; set; }
}
