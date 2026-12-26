using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using DynamicData;
using FortnitePorting.Framework;
using FortnitePorting.Models.Files;
using CUE4Parse.UE4.VirtualFileSystem;

namespace FortnitePorting.Services;

public partial class FilesService : ObservableObject, IService, IResettable
{
    private const int ProgressBatchSize = 2048;

    public FileNode RootFileNode { get; } = new("Files", string.Empty, ENodeType.Folder);

    public SourceCache<FlatItem, string> FlatViewAssetCache = new(item => item.Path);

    [ObservableProperty, NotifyPropertyChangedFor(nameof(LoadingPercentageText))] private int _loadedFiles;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LoadingPercentageText))] private int _totalFiles = int.MaxValue;
    [ObservableProperty] private bool _isLoading = true;

    public string LoadingPercentageText => $"{(LoadedFiles == 0 && TotalFiles == 0 ? 0 : LoadedFiles * 100f / TotalFiles):N0}%";

    public void Reset()
    {
        RootFileNode.Clear();
        FlatViewAssetCache.Dispose();
        FlatViewAssetCache = new SourceCache<FlatItem, string>(item => item.Path);
        LoadedFiles = 0;
        TotalFiles = int.MaxValue;
        IsLoading = true;
    }

    public async Task Initialize()
    {
        if (UEParse.Provider is null) return;

        await TaskService.RunDispatcherAsync(() =>
        {
            IsLoading = true;
            LoadedFiles = 0;
        });

        await TaskService.RunAsync(BuildFileList);

        await TaskService.RunDispatcherAsync(() => IsLoading = false);
    }

    private void BuildFileList()
    {
        var totalFiles = UEParse.Provider.Files.Count;
        TaskService.PostDispatcher(() => TotalFiles = totalFiles);

        var flatItems = new List<FlatItem>(totalFiles);
        var processed = 0;
        var lastReported = 0;

        foreach (var (_, file) in UEParse.Provider.Files)
        {
            processed++;

            var path = file.Path;
            if (IsValidFilePath(path))
            {
                var sourceVfsName = string.Empty;
                if (file is VfsEntry vfsEntry)
                    sourceVfsName = vfsEntry.Vfs.Name;

                flatItems.Add(new FlatItem(path, sourceVfsName));
                InsertPathIntoTree(RootFileNode, path, sourceVfsName);
            }

            if (processed - lastReported >= ProgressBatchSize || processed == totalFiles)
            {
                lastReported = processed;
                var report = processed;
                TaskService.PostDispatcher(() => LoadedFiles = report);
            }
        }

        FlatViewAssetCache.Edit(updater => updater.AddOrUpdate(flatItems));
    }

    private static void InsertPathIntoTree(FileNode root, string path, string sourceVfsName)
    {
        var parentNode = root;
        root.AddVfsName(sourceVfsName);

        var span = path.AsSpan();
        var start = 0;
        var length = span.Length;

        while (start < length)
        {
            while (start < length && span[start] == '/')
                start++;

            if (start >= length)
                break;

            var slashOffset = span[start..].IndexOf('/');
            var end = slashOffset < 0 ? length : start + slashOffset;

            var nextStart = end;
            while (nextStart < length && span[nextStart] == '/')
                nextStart++;

            var partSpan = span.Slice(start, end - start);

            if (!parentNode.TryGetChild(partSpan, out var childNode))
            {
                var isFile = nextStart >= length;
                var part = partSpan.ToString();
                var nodePath = isFile ? path : path[..end];
                childNode = new FileNode(part, nodePath, isFile ? ENodeType.File : ENodeType.Folder, sourceVfsName);
                parentNode.AddChild(part, childNode);
            }
            else
            {
                childNode.AddVfsName(sourceVfsName);
            }

            parentNode = childNode;
            start = nextStart;
        }
    }

    private static bool IsValidFilePath(string path)
    {
        var isValidExtension = path.EndsWith(".uasset", StringComparison.Ordinal)
                               || path.EndsWith(".umap", StringComparison.Ordinal)
                               || path.EndsWith(".ufont", StringComparison.Ordinal);
        return isValidExtension && !path.Contains("/_Verse/", StringComparison.Ordinal);
    }
}
