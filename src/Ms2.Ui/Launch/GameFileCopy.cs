using Microsoft.Win32.SafeHandles;
using Ms2.Formats.Pack;

namespace Ms2.Ui.Launch;

/// <summary>How a copy ended. SourceGone: the folder it reads from cannot be read any more (a card or a stick was taken out).</summary>
public enum CopyEnd { Done, Stopped, NoSpace, SourceGone, Failed }

/// <summary>
/// Copies the chosen game files into the app's own folder. A file has its name only when it is whole; until then it is
/// "&lt;name&gt;.&lt;size&gt;.part", and the next run goes on from its last place that is safely on the disk, after a break of any kind.
/// With <paramref name="move"/> an original is deleted, once its copy is compared with it byte by byte, before the next file is begun.
/// Run on a worker; the numbers are read from another thread.
/// </summary>
public sealed class GameFileCopy(IFileTree source, IReadOnlyList<GameFile> files, string target, bool move, Func<long> free)
{
    /// <summary>What is written before it is put on the disk for sure: at most so much is copied again after a break. Tests set it.</summary>
    internal int Safe = 64 << 20;
    const int Block = 4 << 20;
    /// <summary>Left free by the copy itself: a full disk makes other apps fail.</summary>
    public const long Spare = 200 << 20;
    /// <summary>What the first preparation makes (the tables, and the textures of a phone that cannot read the client's).</summary>
    public const long Preparation = 1_700_000_000;

    long copied, checkedBytes, kept;
    volatile string current;
    volatile bool checking;

    public string Target => target;
    /// <summary>The bytes of all files, and those that are in the app's folder.</summary>
    public long Total { get; } = files.Sum(f => f.Size);
    public long Copied => Interlocked.Read(ref copied);
    /// <summary>All the work, for the bar and the time left: with <c>move</c> each byte is read a second time.</summary>
    public long Work => Total * (move ? 2 : 1);
    public long WorkDone => Copied + Interlocked.Read(ref checkedBytes);
    /// <summary>The work that an earlier run had done.</summary>
    public long Kept => Interlocked.Read(ref kept);
    /// <summary>The file in work, and whether its copy is being compared with it.</summary>
    public string Current => current;
    public bool Checking => checking;
    public Exception Why { get; private set; }
    /// <summary>Originals that could not be deleted: they stay where they are.</summary>
    public int NotDeleted { get; private set; }

    /// <summary>For tests: called before each write with the bytes written so far.</summary>
    internal Action<long> Writing;

    /// <summary>The order of the work: the data file before its index and Xml at the very end, so that a folder whose files went over in
    /// part is still known as what it is.</summary>
    internal static IEnumerable<GameFile> Ordered(IEnumerable<GameFile> files) =>
        files.OrderBy(f => f.Path.Contains('/') ? 0 : 1).ThenBy(f => f.Path.EndsWith(".m2h", StringComparison.OrdinalIgnoreCase) ? 1 : 0);

    /// <summary>The room on the target's disk the copy needs, and the first preparation after it. Moving on the same disk needs room for the
    /// largest file only, as each one's original goes before the next begins.</summary>
    public static long Room(IEnumerable<GameFile> files, string target, bool move, bool sameDisk)
    {
        long sum = 0, largest = 0;
        foreach (var f in files)
        {
            if (There(target, f)) continue;
            var part = new FileInfo(PartPath(target, f));
            long left = f.Size - (part.Exists ? Math.Min(part.Length, f.Size) : 0);
            sum += left;
            largest = Math.Max(largest, left);
        }
        return move && sameDisk ? Math.Max(largest + Spare, Preparation) : sum + Math.Max(Spare, Preparation);
    }

    /// <summary>A file of this name and size is in the target.</summary>
    internal static bool There(string target, GameFile f) => PackSet.ResolveFile(target, f.Path) is { } at && new FileInfo(at).Length == f.Size;

    static string PartPath(string target, GameFile f) => Path.Combine(target, f.Path) + "." + f.Size + ".part";

    public CopyEnd Run(CancellationToken stop)
    {
        SafeFileHandle from = null;
        bool reading = false;
        try
        {
            foreach (var f in Ordered(files))
            {
                stop.ThrowIfCancellationRequested();
                (current, checking) = (f.Name, false);
                reading = true;
                from = source.Open(f.Id);
                reading = false;
                string done = PackSet.ResolveFile(target, f.Path);
                if (done != null && There(target, f) && SameEnds(from, done, f.Size, ref reading))
                    Count(ref copied, f.Size, true);
                else
                {
                    string part = PartPath(target, f);
                    Directory.CreateDirectory(Path.GetDirectoryName(part)!);
                    if (!Copy(from, f, part, stop, ref reading)) return CopyEnd.NoSpace;
                    File.Move(part, done ?? Path.Combine(target, f.Path), true);
                }
                if (move)
                {
                    checking = true;
                    if (!Same(from, PackSet.ResolveFile(target, f.Path), f.Size, stop, ref reading))
                    {
                        // nothing is deleted; the copy is made again by the next run
                        File.Delete(PackSet.ResolveFile(target, f.Path));
                        Why = new IOException("the copy of " + f.Name + " differs from the original");
                        return CopyEnd.Failed;
                    }
                }
                from.Dispose();
                from = null;
                if (move && !source.Delete(f.Id)) NotDeleted++;
            }
            RemoveParts();
            return CopyEnd.Done;
        }
        catch (OperationCanceledException) { return CopyEnd.Stopped; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            Why = e;
            return reading ? CopyEnd.SourceGone : NoRoom(e) || free() < Block ? CopyEnd.NoSpace : CopyEnd.Failed;
        }
        finally { from?.Dispose(); checking = false; }
    }

    const int NoSpaceLeft = 28, QuotaReached = 122;     // ENOSPC, EDQUOT
    static bool NoRoom(Exception e) => e is IOException && (e.HResult is NoSpaceLeft or QuotaReached || (e.HResult & 0xffff) == 0x70 && OperatingSystem.IsWindows());

    void Count(ref long sum, long bytes, bool before = false)
    {
        Interlocked.Add(ref sum, bytes);
        if (before) Interlocked.Add(ref kept, bytes);
    }

    /// <summary>False when the rest of the file has no room.</summary>
    bool Copy(SafeFileHandle from, GameFile f, string part, CancellationToken stop, ref bool reading)
    {
        long at = Resume(from, f, part, ref reading);
        Count(ref copied, at, true);
        if (free() < f.Size - at + Spare / 4) return false;
        using var to = File.OpenHandle(part, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        RandomAccess.SetLength(to, at);
        var buffer = new byte[Block];
        while (at < f.Size)
        {
            stop.ThrowIfCancellationRequested();
            reading = true;
            int n = RandomAccess.Read(from, buffer.AsSpan(0, (int)Math.Min(Math.Min(Block, Safe - at % Safe), f.Size - at)), at);
            if (n <= 0) throw new EndOfStreamException("the original of " + f.Name + " ends early");
            reading = false;
            Writing?.Invoke(at);
            RandomAccess.Write(to, buffer.AsSpan(0, n), at);
            // the next bytes are only begun when these are on the disk: that is what Resume counts on
            if ((at + n) % Safe == 0) RandomAccess.FlushToDisk(to);
            at += n;
            Count(ref copied, n);
        }
        RandomAccess.FlushToDisk(to);
        return true;
    }

    /// <summary>Where the copy of a file goes on: the last place before which everything was put on the disk, when what is there is of this
    /// original; 0 otherwise.</summary>
    long Resume(SafeFileHandle from, GameFile f, string part, ref bool reading)
    {
        var info = new FileInfo(part);
        if (!info.Exists) return 0;
        long at = Math.Max(0, Math.Min(info.Length, f.Size) - 1) / Safe * Safe;
        return at > 0 && SameEnds(from, part, at, ref reading) ? at : 0;
    }

    const int End = 1 << 20;

    /// <summary>Whether the first <paramref name="length"/> bytes begin and end as the original's do. Another version's file differs there:
    /// its first entry and every later one are coded anew.</summary>
    static bool SameEnds(SafeFileHandle from, string copy, long length, ref bool reading)
    {
        using var to = File.OpenHandle(copy);
        return Same(from, to, 0, Math.Min(End, length), default, null, ref reading) && Same(from, to, Math.Max(0, length - End), length, default, null, ref reading);
    }

    bool Same(SafeFileHandle from, string copy, long length, CancellationToken stop, ref bool reading)
    {
        using var to = File.OpenHandle(copy);
        return Same(from, to, 0, length, stop, n => Count(ref checkedBytes, n), ref reading);
    }

    static bool Same(SafeFileHandle a, SafeFileHandle b, long at, long end, CancellationToken stop, Action<int> compared, ref bool reading)
    {
        int size = (int)Math.Min(Block, Math.Max(0, end - at));
        byte[] x = new byte[size], y = new byte[size];
        while (at < end)
        {
            stop.ThrowIfCancellationRequested();
            int want = (int)Math.Min(size, end - at);
            reading = true;
            if (!Fill(a, x.AsSpan(0, want), at)) return false;
            reading = false;
            if (!Fill(b, y.AsSpan(0, want), at) || !x.AsSpan(0, want).SequenceEqual(y.AsSpan(0, want))) return false;
            at += want;
            compared?.Invoke(want);
        }
        return true;
    }

    static bool Fill(SafeFileHandle h, Span<byte> into, long at)
    {
        while (into.Length > 0)
        {
            int n = RandomAccess.Read(h, into, at);
            if (n <= 0) return false;
            into = into[n..];
            at += n;
        }
        return true;
    }

    /// <summary>What an earlier run began of files that are whole now, or of another version's.</summary>
    void RemoveParts()
    {
        foreach (var dir in files.Select(f => Path.GetDirectoryName(Path.Combine(target, f.Path))).Distinct())
            if (Directory.Exists(dir))
                foreach (var p in Directory.GetFiles(dir, "*.part"))
                    if (IsPart(Path.GetFileName(p))) File.Delete(p);
    }

    /// <summary>A name this class gave: "Npc.m2d.1084227584.part".</summary>
    internal static bool IsPart(string name)
    {
        var bits = name.Split('.');
        return bits.Length == 4 && bits[1] is "m2d" or "m2h" or "fsb" or "fev" && bits[3] == "part" && long.TryParse(bits[2], out _);
    }
}

/// <summary>The time a work of known size still takes, by its pace over the last seconds.</summary>
public sealed class TimeLeft
{
    const double Window = 20, First = 4;
    readonly Queue<(double At, long Done)> seen = new();

    /// <summary>The seconds left, null while the pace is not known: at the beginning, and while nothing moves.</summary>
    public double? Next(double now, long done, long total)
    {
        seen.Enqueue((now, done));
        while (seen.Count > 2 && now - seen.Peek().At > Window) seen.Dequeue();
        var (at, before) = seen.Peek();
        return now - at < First || done <= before ? null : (total - done) * (now - at) / (done - before);
    }
}
