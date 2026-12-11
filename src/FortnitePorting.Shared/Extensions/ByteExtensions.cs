namespace FortnitePorting.Shared.Extensions;

public static class ByteExtensions
{
    extension(long bytes)
    {
        public string FormatBytes() => bytes switch
        {
            < 1024 => $"{bytes} B",
            < 1024 * 1024 => $"{bytes / 1024d:0.0} KB",
            _ => $"{bytes / 1024d / 1024d:0.0} MB",
        };
    }
}
