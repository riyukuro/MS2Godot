namespace ServerData;

/// <summary>Reads a folder that may come from a stranger: links that lead in circles, to a device or to nothing do no harm.</summary>
static class FolderFiles
{
    /// <summary>Files and folders below one folder; ten times what a pack may hold.</summary>
    const int Most = 200_000;

    /// <summary>Every file below a folder, with the place that its links lead to. Linked folders are read as well, but not one that is on the way already.</summary>
    public static List<(string Path, string Real)> Below(string root) => Below(root, false);

    /// <summary>The same folder, for the readers of the game's data, which follow each link: one that leads in a circle ends here.</summary>
    public static string Data(string root)
    {
        if (Directory.Exists(root)) Below(root, true);
        return root;
    }

    static List<(string Path, string Real)> Below(string root, bool noCircles)
    {
        var found = new List<(string, string)>();
        string top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        int seen = 0;
        Walk(top, [Real(new DirectoryInfo(top), top) ?? top]);
        return found;

        // way: the real places of this folder and of those above it. It is read at its real place: a name through many links is slow
        void Walk(string folder, List<string> way)
        {
            foreach (var e in new DirectoryInfo(way[^1]).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }))
            {
                if (++seen > Most) throw new ToolException($"{root} has more than {Most} files and folders, with what its links lead to");
                string path = Path.Combine(folder, e.Name), real = Real(e, e.FullName);
                if (e is not DirectoryInfo) found.Add((path, real));
                else if (real != null && !way.Contains(real)) Walk(path, [.. way, real]);
                else if (noCircles) throw new ToolException($"{path}: a link that leads in a circle");
            }
        }
    }

    /// <summary>Where a link leads to, null for a link in a circle; the place itself for all else.</summary>
    static string Real(FileSystemInfo e, string place)
    {
        try { return e.LinkTarget == null ? place : Path.TrimEndingDirectorySeparator(e.ResolveLinkTarget(true).FullName); }
        catch (IOException) { return null; }
    }

    /// <summary>The size of a file or of the one it links to; 0 for a device and a pipe, -1 when it is not there.</summary>
    public static long Size(string path)
    {
        var f = new FileInfo(path);
        return Real(f, f.FullName) is { } real && new FileInfo(real) is { Exists: true } there ? there.Length : -1;
    }

    /// <summary>What keeps a file from being read, null for nothing.</summary>
    public static string Fault(string path, long most) => Size(path) switch
    {
        -1 => "a link to a file that is not there",
        var size when size < 1 || size > most => $"a file of {size} bytes; at most {most}",
        _ => null,
    };
}
