using Microsoft.Win32.SafeHandles;

namespace Ms2.Formats.Cache;

/// <summary>
/// Reads files once and keeps nothing: the system holds what was read in its file cache (memory it gives up at once when a program
/// asks for it), so a later read of a few kilobytes out of them does not wait for the disk. An SSD sleeps after a tenth of a second without
/// work, and its next read then takes 5 to 15 ms instead of 0.2: a frame of the game, when the game's thread is the reader.
/// </summary>
public static class FileCacheWarmer
{
    const int Piece = 1 << 18;
    const long MB = 1L << 20;

    /// <summary>The bytes worth reading on a machine with <paramref name="available"/> bytes of memory that programs could still take: a
    /// sixteenth of it, 512 MB at most; 0 when it is not known.</summary>
    public static long Room(long available) => Math.Clamp(available / 16, 0, 512 * MB);

    /// <summary>
    /// Of groups of files, the most wanted first, those that are read with <paramref name="room"/> bytes: a group is read whole or not at
    /// all (half of an archive would leave it to chance which of its entries are fast), and one too large does not keep out a smaller one
    /// after it. A file that is missing or cannot be asked counts nothing and is left out.
    /// </summary>
    public static List<string> Choose(IEnumerable<IReadOnlyList<string>> groups, long room)
    {
        var chosen = new List<string>();
        foreach (var group in groups)
        {
            var there = new List<string>();
            long size = 0;
            foreach (var path in group)
            {
                if (path == null) continue;
                try
                {
                    var f = new FileInfo(path);
                    if (!f.Exists) continue;
                    size += f.Length;
                    there.Add(path);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            if (size > room) continue;
            room -= size;
            chosen.AddRange(there);
        }
        return chosen;
    }

    /// <summary>Reads the files one after the other, start to end; the bytes read. One that cannot be read is passed over: its reader reports
    /// it. No sequential hint is given: Windows lets the pages of such a read go first.</summary>
    public static long Read(IEnumerable<string> files)
    {
        var piece = GC.AllocateUninitializedArray<byte>(Piece);
        long all = 0;
        foreach (var path in files)
        {
            try
            {
                using SafeFileHandle h = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long at = 0;
                for (int n; (n = RandomAccess.Read(h, piece, at)) > 0; at += n) { }
                all += at;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return all;
    }
}
