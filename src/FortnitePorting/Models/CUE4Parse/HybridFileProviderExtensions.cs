using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CUE4Parse.UE4.IO;
using CUE4Parse.UE4.Readers;
using CUE4Parse.Utils;
using EpicManifestParser.UE;

namespace FortnitePorting.Models.CUE4Parse;

public static class HybridFileProviderExtensions
{
    extension(HybridFileProvider provider)
    {
        public async Task RegisterFiles(FBuildPatchAppManifest manifest)
        {
            var targetCacheDirectory = Path.Combine(UEParse.CacheFolder.FullName, "uondemandtoc", manifest.Meta.BuildVersion);
            Directory.CreateDirectory(targetCacheDirectory);

            foreach (var file in manifest.Files)
            {
                if (!file.FileName.Contains("FortniteGame/Content/Paks")) continue;

                UEParse.UpdateStatus($"Registering {file.FileName.SubstringAfterLast("/")}");

                var extension = file.FileName.SubstringAfter('.').ToLower();
                if (extension is "pak" or "utoc")
                {
                    provider.RegisterVfs(file.FileName, (Stream[]) [file.GetStream()],
                        name => new FStreamArchive(name,
                            manifest.Files.First(subFile => subFile.FileName.Equals(name)).GetStream()));
                }

                if (extension is "uondemandtoc" && provider.LoadOnDemandTocs)
                {
                    var targetPath = Path.Combine(targetCacheDirectory, file.FileName.SubstringAfterLast("/"));
                    if (!File.Exists(targetPath))
                    {
                        await using var fileStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write);
                        await file.GetStream().CopyToAsync(fileStream);
                    }

                    var archive = new FByteArchive(targetPath, await File.ReadAllBytesAsync(targetPath), provider.Versions);
                    var ioChunkToc = new IoChunkToc(archive);

                    await provider.RegisterVfsAsync(ioChunkToc);
                }
            }
        }
    }
}
