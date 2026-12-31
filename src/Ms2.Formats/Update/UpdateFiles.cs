using System.Runtime.InteropServices;

namespace Ms2.Formats.Update;

/// <summary>What an update does to the disk, one call a change, so that the tests can stop between two of them and stand in for a system
/// that holds a file.</summary>
public class UpdateFiles
{
    /// <summary>A file to a free name, or over another file: at no moment is there neither.</summary>
    public virtual void Move(string from, string to)
    {
        if (OperatingSystem.IsWindows() && File.Exists(to)) MayChange(new FileInfo(to));
        File.Move(from, to, true);
    }

    /// <summary>Windows neither replaces nor deletes a file that is marked read-only.</summary>
    static void MayChange(FileSystemInfo f) { if (f.Attributes.HasFlag(FileAttributes.ReadOnly)) f.Attributes &= ~FileAttributes.ReadOnly; }

    /// <summary>A folder to a free name of the same disk.</summary>
    public virtual void MoveFolder(string from, string to) => Directory.Move(from, to);

    public virtual void DeleteFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
            foreach (var f in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })) MayChange(f);
        Directory.Delete(folder, true);     // a link in it goes, not what it leads to
    }

    public virtual void DeleteFile(string path) => File.Delete(path);

    /// <summary>A second name for a file; false when the disk has no such thing. Windows has it, but deletes no name of a program or library that
    /// runs, under whichever name it was started (tried on Windows 10): the folder of the update would stay.</summary>
    public virtual bool Link(string from, string to) => !OperatingSystem.IsWindows() && link(from, to) == 0;

    /// <summary>The file a second time: a second name, or a copy with its mode that is on the disk.</summary>
    public void Second(string from, string to)
    {
        if (!Link(from, to)) Copy(from, to);
    }

    public static void Copy(string from, string to)
    {
        File.Copy(from, to, true);
        using var f = new FileStream(to, FileMode.Open, FileAccess.ReadWrite);
        f.Flush(true);
    }

    /// <summary>Waits until the renames so far are on the disk. Windows' own file system writes them in their order by itself.</summary>
    public virtual void Settle(string folder)
    {
        if (OperatingSystem.IsWindows()) return;
        int at = open(folder, 0);
        if (at < 0) return;
        syncfs(at);
        close(at);
    }

    [DllImport("libc")] static extern int link([MarshalAs(UnmanagedType.LPUTF8Str)] string from, [MarshalAs(UnmanagedType.LPUTF8Str)] string to);
    [DllImport("libc")] static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc")] static extern int syncfs(int at);
    [DllImport("libc")] static extern int close(int at);
}

/// <summary>
/// Which clients run from a game folder: each holds a small file of the user folder together with the others, and the one that changes the
/// folder holds it alone. The system lets go of it when a client ends, however it ends.
/// That file is one user's. On Linux the game folder itself is held the same way, which another user of the PC sees too; it needs no file
/// that all of them may write. On Windows the open program and packs of the other user's client stop the change.
/// </summary>
public sealed class GameFolderHold : IDisposable
{
    readonly string path;
    readonly string folder;
    FileStream held;
    int heldFolder = -1;

    public GameFolderHold(string userFolder, string gameFolder)
    {
        folder = gameFolder;
        path = Path.Combine(userFolder, "update", "running-" + Key(gameFolder));
        Directory.CreateDirectory(Path.GetDirectoryName(path));
    }

    internal static string Key(string gameFolder)
    {
        string name = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameFolder));
        if (OperatingSystem.IsWindows()) name = name.ToUpperInvariant();
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)))[..16].ToLowerInvariant();
    }

    public bool Alone { get; private set; }

    /// <summary>Holds it with the others; false while one changes the folder.</summary>
    public bool Share() => Take(false);

    /// <summary>Holds it alone; false, and as before, when another client runs from the folder.</summary>
    public bool TakeAlone()
    {
        if (Alone) return true;
        bool had = held != null;
        if (Take(true)) return true;
        if (had) Take(false);
        return false;
    }

    bool Take(bool alone)
    {
        Dispose();
        try
        {
            held = new FileStream(path, FileMode.OpenOrCreate, alone ? FileAccess.ReadWrite : FileAccess.Read, alone ? FileShare.None : FileShare.Read, 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        if (!TakeFolder(alone)) { Dispose(); return false; }
        Alone = alone;
        return true;
    }

    /// <summary>False only when another client has it: a disk that cannot hold a folder so is as it was without this.</summary>
    bool TakeFolder(bool alone)
    {
        if (!OperatingSystem.IsLinux()) return true;
        heldFolder = open(folder, CloseOnExec);       // the client this one starts must not hold it too
        return heldFolder < 0 || flock(heldFolder, (alone ? Exclusive : Shared) | DoNotWait) == 0 || Marshal.GetLastPInvokeError() != WouldWait;
    }

    public void Dispose()
    {
        held?.Dispose();
        held = null;
        if (heldFolder >= 0) { flock(heldFolder, GiveBack); close(heldFolder); }     // closing alone leaves it to a program that is just being started
        heldFolder = -1;
        Alone = false;
    }

    const int CloseOnExec = 0x80000, Shared = 1, Exclusive = 2, DoNotWait = 4, GiveBack = 8, WouldWait = 11;
    [DllImport("libc", SetLastError = true)] static extern int flock(int at, int how);
    [DllImport("libc")] static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc")] static extern int close(int at);
}
