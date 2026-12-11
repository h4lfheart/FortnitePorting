namespace FortnitePorting.Models.Updates;

public record UpdateDownloadResult
{
    public string? StagedPath { get; init; }
    public string? Error { get; init; }
}
