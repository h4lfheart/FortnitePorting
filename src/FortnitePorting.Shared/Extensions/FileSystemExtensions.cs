namespace FortnitePorting.Shared.Extensions;

public static class FileSystemExtensions
{
    public static bool TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool CanWriteToDirectory(string directory)
    {
        var probe = Path.Combine(directory, $".write-probe-{Guid.NewGuid():N}");
        try
        {
            using var _ = File.Create(probe);

            TryDeleteFile(probe);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            TryDeleteFile(probe);
            return false;
        }
        catch (IOException)
        {
            TryDeleteFile(probe);
            return false;
        }
    }

    public static bool TryWriteFile(Stream stream, string destination)
    {
        var temporary = destination + ".partial";
        try
        {
            using (var file = File.Create(temporary))
                stream.CopyTo(file);

            File.Move(temporary, destination, overwrite: true);
            return true;
        }
        catch (Exception)
        {
            TryDeleteFile(temporary);
            return false;
        }
    }

    public static void Copy(string sourceDirectory, string targetDirectory)
    {
        Copy(new DirectoryInfo(sourceDirectory), new DirectoryInfo(targetDirectory));
    }

    public static void Copy(DirectoryInfo source, DirectoryInfo target)
    {
        Directory.CreateDirectory(target.FullName);

        foreach (var file in source.GetFiles())
            file.CopyTo(Path.Combine(target.FullName, file.Name), true);

        foreach (var subDirectory in source.GetDirectories())
            Copy(subDirectory, target.CreateSubdirectory(subDirectory.Name));
    }
}
