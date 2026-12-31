namespace Ms2.Formats.Cache;

/// <summary>
/// Reads of parts of files whose data nobody keeps (<see cref="FileCacheWarmer"/> for whole files), done by a worker in steps: a step ends
/// between two reads when others need the drive, and after a few reads of a slow one, which is then left alone
/// (<see cref="FileCacheWarmer.Pace"/>). The worker's thread is given back meanwhile; who started it starts the next step.
/// </summary>
/// <param name="count">How many reads there are.</param>
/// <param name="read">Does one of them; the bytes it read.</param>
/// <param name="room">The bytes worth reading; the read that passes them is the last.</param>
/// <param name="pace">What is known of the drive; the readers of one drive share it, one at a time.</param>
/// <param name="nowMs">The clock; a test's own.</param>
public sealed class SparingReads(int count, Func<int, long> read, long room, FileCacheWarmer.Pace pace, Func<double>? nowMs = null)
{
    /// <summary>The pauses of a slow drive are gathered up to this many ms: a step for each small read would be a task for each.</summary>
    const double PauseMs = 60;

    readonly Func<double> now = nowMs ?? (static () => System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
    int next;
    double owed, from = double.NegativeInfinity;

    /// <summary>The bytes read so far.</summary>
    public long Bytes { get; private set; }
    /// <summary>Nothing is left to do: all is read, the room is used, or the drive takes too long.</summary>
    public bool Done => next >= count || Bytes >= room || pace.GaveUp;
    /// <summary>The next step may start (a slow drive's pause is over).</summary>
    public bool Due => now() >= from;

    /// <summary>Reads on until all is done, <paramref name="giveWay"/> says so (asked before each read) or a slow drive needs its pause.</summary>
    public void Step(Func<bool> giveWay)
    {
        while (!Done && !giveWay())
        {
            pace.Opens();
            double t = now();
            long n = read(next++);
            Bytes += n;
            owed += pace.Took(n, now() - t);
            if (owed < PauseMs) continue;
            from = now() + owed;
            owed = 0;
            return;
        }
    }
}
