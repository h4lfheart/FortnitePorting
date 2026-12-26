using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace FortnitePorting.Models.Files;

public class FileNode
{
    private HashSet<string>? _containedVfsNames;
    private Dictionary<string, FileNode>? _children;

    public string Name { get; }
    public string Path { get; }
    public string VfsName { get; }
    public ENodeType Type { get; }
    public int FileChildCount { get; set; }
    public int FolderChildCount { get; set; }

    public IReadOnlyDictionary<string, FileNode> Children => _children ?? (IReadOnlyDictionary<string, FileNode>) ReadOnlyDictionary<string, FileNode>.Empty;

    public FileNode(string name, string path, ENodeType type, string vfsName = "")
    {
        Name = name;
        Path = path;
        Type = type;
        VfsName = vfsName;
    }

    public void AddVfsName(string vfsName)
    {
        if (string.IsNullOrEmpty(vfsName) || vfsName == VfsName)
            return;

        if (_containedVfsNames is null)
        {
            _containedVfsNames = [];
            if (!string.IsNullOrEmpty(VfsName))
                _containedVfsNames.Add(VfsName);
        }

        _containedVfsNames.Add(vfsName);
    }

    public bool HasVfsOverlap(HashSet<string> activeVfsNames)
    {
        if (_containedVfsNames is not null)
            return _containedVfsNames.Overlaps(activeVfsNames);

        return !string.IsNullOrEmpty(VfsName) && activeVfsNames.Contains(VfsName);
    }

    public void AddChild(string name, FileNode child)
    {
        _children ??= new Dictionary<string, FileNode>();
        _children[name] = child;

        if (child.Type is ENodeType.Folder)
            FolderChildCount++;
        else
            FileChildCount++;
    }

    public bool TryGetChild(string name, out FileNode child)
    {
        if (_children is null)
        {
            child = null!;
            return false;
        }

        return _children.TryGetValue(name, out child!);
    }

    public bool TryGetChild(ReadOnlySpan<char> name, out FileNode child)
    {
        if (_children is null)
        {
            child = null!;
            return false;
        }

        return _children.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out child!);
    }

    public void Clear()
    {
        _children?.Clear();
        _containedVfsNames?.Clear();
        _containedVfsNames = null;
        FileChildCount = 0;
        FolderChildCount = 0;
    }
}
