using Microsoft.Win32.SafeHandles;
using Ms2.Formats.Pack;

namespace Ms2.Ui.Launch;

/// <summary>How a copy ended. SourceGone: the folder it reads from cannot be read any more (a card or a stick was taken out).</summary>
public enum CopyEnd { Done, Stopped, NoSpace, SourceGone, Failed }

/// <summary>
/// Copies the chosen game files into the app's own folder. A file has its name only when it is whole; until then it is
/// "&lt;name&gt;.&lt;size&gt;.part", and the next run goes on from its last place that is safely on the disk, after a break of any kind.
/// With <paramref name="move"/> an original is deleted, once its copy is compared with it byte by byte and is on the disk under its name, before
/// the next file is begun. It stays when it is no other file than the copy, when it changed meanwhile, and when a second file has its name.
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
    /// <summary>For tests: called when a copy is on the disk under its name, before its original is deleted.</summary>
    internal Action<string> OnDisk;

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

    /// <summary>A file as it was when its copy began. Another length or time later: it was written to meanwhile.</summary>
    readonly record struct Facts(long Length, DateTime Written)
    {
        public static Facts Of(SafeFileHandle h) => new(RandomAccess.GetLength(h), File.GetLastWriteTimeUtc(h));
    }

    public CopyEnd Run(CancellationToken stop)
    {
        SafeFileHandle from = null;
        bool reading = false;
        try
        {
            var own = OwnFolders(ref reading);
            foreach (var f in Ordered(files))
            {
                stop.ThrowIfCancellationRequested();
                (current, checking) = (f.Name, false);
                if (f.In != null && own.Contains(f.In))
                {
                    // the chosen folder is the one the copies go to: this is no original beside a copy but the only file
                    Count(ref copied, f.Size, true);
                    if (move) Count(ref checkedBytes, f.Size);
                    continue;
                }
                reading = true;
                from = source.Open(f.Id);
                var was = Facts.Of(from);
                reading = false;
                if (was.Length != f.Size) return Fail("the original of " + f.Name + " has " + was.Length + " bytes, not the " + f.Size + " its folder told");
                string done = PackSet.ResolveFile(target, f.Path);
                bool there = done != null && There(target, f) && SameEnds(from, done, f.Size, ref reading);
                if (there && (move || was.Written > File.GetLastWriteTimeUtc(done)))
                    there = Compared(from, done, f.Size, stop, ref reading);
                if (there) Count(ref copied, f.Size, true);
                else
                {
                    string part = PartPath(target, f);
                    Directory.CreateDirectory(Path.GetDirectoryName(part)!);
                    if (!Copy(from, f, was, part, stop, ref reading)) return CopyEnd.NoSpace;
                    // what differs gets no name, and what was here before stays: the next run makes the copy anew
                    if (move && !Compared(from, part, f.Size, stop, ref reading)) { File.Delete(part); return Fail("the copy of " + f.Name + " differs from the original"); }
                    if (Facts.Of(from) != was) { File.Delete(part); return Fail("the original of " + f.Name + " changed while it was copied"); }
                    if (done != null) SetIndexAside(ref reading);
                    File.Move(part, done ?? Path.Combine(target, f.Path), true);
                }
                from.Dispose();
                from = null;
                if (!move) continue;
                PutOnDisk(PackSet.ResolveFile(target, f.Path));
                reading = true;
                using (var again = source.Open(f.Id))
                    if (Facts.Of(again) != was) { reading = false; return Fail("the original of " + f.Name + " changed while it was copied"); }
                reading = false;
                if (f.Twin || !source.Delete(f.Id)) NotDeleted++;
            }
            RemoveParts();
            return CopyEnd.Done;
        }
        catch (OperationCanceledException) { return CopyEnd.Stopped; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException or NotSupportedException)
        {
            Why = e;
            return reading ? CopyEnd.SourceGone : NoRoom(e) || free() < Block ? CopyEnd.NoSpace : CopyEnd.Failed;
        }
        finally { from?.Dispose(); checking = false; }
    }

    CopyEnd Fail(string why)
    {
        Why = new IOException(why);
        return CopyEnd.Failed;
    }

    /// <summary>The folders of the originals that are the target's own, by whatever address they were chosen: a file made here shows there.</summary>
    HashSet<string> OwnFolders(ref bool reading)
    {
        var own = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (folder, place) in files.Where(f => f.In != null).Select(f => (f.In, Path.GetDirectoryName(f.Path) ?? "")).Distinct())
        {
            string here = place == "" ? target : PackSet.ResolveDirectory(target, place);
            if (here == null || !Directory.Exists(here)) continue;
            // a name RemoveParts knows, should the app end right here
            string name = "MS2Godot.m2d." + Random.Shared.NextInt64(1, long.MaxValue) + ".part", at = Path.Combine(here, name);
            File.WriteAllBytes(at, Array.Empty<byte>());
            try
            {
                reading = true;
                if (source.List(folder).Any(i => i.Name == name)) own.Add(folder);
                reading = false;
            }
            finally { File.Delete(at); }
        }
        return own;
    }

    bool asideAsked;

    /// <summary>Files of another version are about to be replaced. Broken off in the middle, the folder would hold some of both and look whole;
    /// so the index the game reads first goes away now, as the new one comes last.</summary>
    void SetIndexAside(ref bool reading)
    {
        if (asideAsked) return;
        asideAsked = true;
        const string index = "Xml.m2h";
        if (files.FirstOrDefault(f => f.Path.Equals(index, StringComparison.OrdinalIgnoreCase)) is not { } mine || PackSet.ResolveFile(target, index) is not { } here) return;
        if (There(target, mine))
        {
            reading = true;
            using var from = source.Open(mine.Id);
            reading = false;
            using var to = File.OpenHandle(here);
            if (Same(from, to, 0, mine.Size, default, null, ref reading)) return;
        }
        File.Move(here, here + "." + new FileInfo(here).Length + ".part", true);
    }

    /// <summary>A file and its name are on the disk for sure, also one that was there before this run.</summary>
    void PutOnDisk(string file)
    {
        // Windows lets only a writer do it; elsewhere a file the app may only read can be here
        using (var h = File.OpenHandle(file, FileMode.Open, OperatingSystem.IsWindows() ? FileAccess.ReadWrite : FileAccess.Read, FileShare.ReadWrite))
            RandomAccess.FlushToDisk(h);
        OnDisk?.Invoke(file);
    }

    const int NoSpaceLeft = 28, QuotaReached = 122;     // ENOSPC, EDQUOT
    static bool NoRoom(Exception e) => e is IOException && (e.HResult is NoSpaceLeft or QuotaReached || (e.HResult & 0xffff) == 0x70 && OperatingSystem.IsWindows());

    void Count(ref long sum, long bytes, bool before = false)
    {
        Interlocked.Add(ref sum, bytes);
        if (before) Interlocked.Add(ref kept, bytes);
    }

    /// <summary>False when the rest of the file has no room.</summary>
    bool Copy(SafeFileHandle from, GameFile f, Facts was, string part, CancellationToken stop, ref bool reading)
    {
        long at = Resume(from, f, was, part, stop, ref reading);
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
    long Resume(SafeFileHandle from, GameFile f, Facts was, string part, CancellationToken stop, ref bool reading)
    {
        var info = new FileInfo(part);
        if (!info.Exists) return 0;
        long at = Math.Max(0, Math.Min(info.Length, f.Size) - 1) / Safe * Safe;
        if (at == 0 || !SameEnds(from, part, at, ref reading)) return 0;
        // written after the part was: its ends alone do not tell
        return was.Written <= info.LastWriteTimeUtc || Same(from, part, at, stop, null, ref reading) ? at : 0;
    }

    const int End = 1 << 20;

    /// <summary>Whether the first <paramref name="length"/> bytes begin and end as the original's do. Another version's file differs there:
    /// its first entry and every later one are coded anew.</summary>
    static bool SameEnds(SafeFileHandle from, string copy, long length, ref bool reading)
    {
        using var to = File.OpenHandle(copy);
        return Same(from, to, 0, Math.Min(End, length), default, null, ref reading) && Same(from, to, Math.Max(0, length - End), length, default, null, ref reading);
    }

    static bool Same(SafeFileHandle from, string copy, long length, CancellationToken stop, Action<int> compared, ref bool reading)
    {
        using var to = File.OpenHandle(copy);
        return Same(from, to, 0, length, stop, compared, ref reading);
    }

    /// <summary>Whether a copy is its original byte by byte. A move's bar counts what was compared and matched.</summary>
    bool Compared(SafeFileHandle from, string copy, long length, CancellationToken stop, ref bool reading)
    {
        checking = true;
        long before = Interlocked.Read(ref checkedBytes);
        bool same = Same(from, copy, length, stop, move ? n => Count(ref checkedBytes, n) : null, ref reading);
        if (!same) Interlocked.Exchange(ref checkedBytes, before);
        checking = false;
        return same;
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
            if (!Fill(a, x.AsSpan(0, want), at)) throw new EndOfStreamException("an original ends early");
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
