using Microsoft.Win32.SafeHandles;

namespace Ms2.Formats.Cache;

/// <summary>
/// Reads files once and keeps nothing: the system holds what was read in its file cache (memory it gives up at once when a program
/// asks for it), so a later read of a few kilobytes out of them does not wait for the disk. An SSD sleeps after a tenth of a second without
/// work, and its next read then takes 5 to 15 ms instead of 0.2: a frame of the game, when the game's thread is the reader.
/// A drive that takes its time (a hard disk, a memory card, a network folder, an SSD that others keep busy) is not to be held up by
/// it: there the reader stands still while a field loads and leaves the drive alone for most of the time otherwise.
/// </summary>
public static class FileCacheWarmer
{
    const int Piece = 1 << 18;
    const long MB = 1L << 20;

    /// <summary>The drive is judged by this many bytes at a time.</summary>
    const long Sample = 16 * MB;
    /// <summary>A sample at less than about 300 MB/s: between a hard disk (100 to 250) and an SSD (500 and more).</summary>
    const double SlowSampleMs = 53;
    /// <summary>What a file's opening may take on top: an SSD needs a few tenths of a millisecond, a hard disk about ten.</summary>
    const double OpenMs = 1;
    /// <summary>On a slow drive the reader pauses for this many times as long as it read.</summary>
    const int Rest = 3;
    /// <summary>The longest it reads, the pauses aside: what a drive has not given by then costs more than it saves.</summary>
    const double MostMs = 15000;
    /// <summary>The longest it stands still for one field's load.</summary>
    const int MostHoldMs = 180000, HoldStepMs = 100;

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

    /// <summary>What a <see cref="Read"/> did.</summary>
    /// <param name="Slow">The drive was found slow, and left alone for most of the time from then on.</param>
    /// <param name="GaveUp">It ended before the last file: the drive was too slow, or a load took too long.</param>
    public readonly record struct Result(long Bytes, bool Slow, bool GaveUp);

    /// <summary>When and how a <see cref="Read"/> gives way.</summary>
    /// <param name="Stop">The game quits: read no more.</param>
    /// <param name="Hold">Others need the drive (a field loads): a slow one is left to them.</param>
    /// <param name="NowMs">The clock; a test's own.</param>
    /// <param name="Sleep">The pause in ms; a test's own.</param>
    public sealed record Manners(Func<bool>? Stop = null, Func<bool>? Hold = null, Func<double>? NowMs = null, Action<int>? Sleep = null);

    /// <summary>Reads the files one after the other, start to end. One that cannot be read is passed over: its reader reports it. No
    /// sequential hint is given: Windows lets the pages of such a read go first.</summary>
    public static Result Read(IEnumerable<string> files, Manners? manners = null)
    {
        var stop = manners?.Stop;
        var hold = manners?.Hold;
        var now = manners?.NowMs ?? (static () => System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        var sleep = manners?.Sleep ?? Thread.Sleep;
        var piece = GC.AllocateUninitializedArray<byte>(Piece);
        long all = 0, sampled = 0;
        int opened = 0;
        double spent = 0, sample = 0, longest = 0, owed = 0;
        bool slow = false;
        foreach (var path in files)
        {
            SafeFileHandle? h = null;
            double from = double.NaN;
            opened++;
            try
            {
                long at = 0;
                for (int n = 1; n > 0; at += n)
                {
                    if (stop?.Invoke() == true) return new(all, slow, false);
                    if (slow && hold != null)
                        for (int held = 0; hold(); held += HoldStepMs)
                        {
                            if (stop?.Invoke() == true) return new(all, slow, false);
                            if (held >= MostHoldMs) return new(all, slow, true);
                            sleep(HoldStepMs);
                        }
                    if (spent > MostMs) return new(all, slow, true);
                    from = now();
                    h ??= File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    n = RandomAccess.Read(h, piece, at);
                    double took = now() - from;
                    from = double.NaN;
                    all += n;
                    spent += took;
                    if (slow)
                    {
                        owed += took * Rest;
                        if (owed < 1) continue;
                        sleep((int)owed);
                        owed -= (int)owed;
                        continue;
                    }
                    // the longest wait of a sample does not count: an SSD that slept takes up to 60 ms for its first read
                    sample += took;
                    longest = Math.Max(longest, took);
                    if ((sampled += n) < Sample) continue;
                    slow = sample - longest > SlowSampleMs + opened * OpenMs;
                    (sampled, sample, longest, opened) = (0, 0, 0, 0);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // a network folder that is gone takes its time to say so, for each file
                if (!double.IsNaN(from)) spent += now() - from;
            }
            finally { h?.Dispose(); }
        }
        return new(all, slow, false);
    }

    /// <summary>Chooses and reads, and says what was done in one line for the log.</summary>
    public static string Run(IEnumerable<IReadOnlyList<string>> groups, long room, Manners? manners = null)
    {
        if (room <= 0) return "nothing read ahead, the free memory is not known";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var files = Choose(groups, room);
        if (files.Count == 0) return $"nothing read ahead, no file fits into the {room >> 20} MB there is room for";
        var r = Read(files, manners);
        return $"{files.Count} files, {r.Bytes >> 20} MB read ahead in {clock.ElapsedMilliseconds} ms (room {room >> 20} MB)"
            + (r.Slow ? ", slowly: the drive is slow or busy" : "") + (r.GaveUp ? "; given up before the end" : "");
    }
}
