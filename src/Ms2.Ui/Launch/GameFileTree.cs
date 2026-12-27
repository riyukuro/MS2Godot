using Microsoft.Win32.SafeHandles;

namespace Ms2.Ui.Launch;

/// <summary>One name in a folder. <see cref="Id"/> is what the tree opens it by: a path, or the address a phone's file chooser gave.</summary>
public readonly record struct TreeItem(string Name, string Id, bool Folder, long Size);

/// <summary>A folder of files that may have no path (the choice of a phone's file chooser has none).</summary>
public interface IFileTree
{
    string Root { get; }
    /// <summary>What lies in a folder. Throws <see cref="UnauthorizedAccessException"/> when it may not be looked into.</summary>
    IReadOnlyList<TreeItem> List(string folder);
    /// <summary>The file for reads at any place.</summary>
    SafeFileHandle Open(string file);
    /// <summary>Deletes one file; false when that is not allowed.</summary>
    bool Delete(string file);
}

/// <summary>A folder by its path.</summary>
public sealed class DiskTree(string root) : IFileTree
{
    public string Root => root;

    public IReadOnlyList<TreeItem> List(string folder)
    {
        var items = new List<TreeItem>();
        if (!Directory.Exists(folder)) return items;
        foreach (var e in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            // a link counts as what it leads to
            var at = e.LinkTarget != null ? e.ResolveLinkTarget(true) ?? e : e;
            if (!at.Exists) continue;
            items.Add(new(e.Name, e.FullName, at is DirectoryInfo, at is FileInfo f ? f.Length : 0));
        }
        return items;
    }

    public SafeFileHandle Open(string file) => File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

    public bool Delete(string file)
    {
        try { File.Delete(file); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
