using System.Threading;

namespace Ms2.Audio;

/// <summary>
/// The bookkeeping of a main thread that hands batches of decodes to a pool thread and takes each result back on the main
/// thread: which results still belong to the current owner (a bank, a node in the tree) and how many are on their way.
/// <see cref="Renew"/> (a new bank, the node leaving) makes every batch started before it stale: its pool loop stops at
/// its next item (<see cref="Stale"/>) and a result that lands after it is dropped (<see cref="Land"/>) without counting,
/// so a batch of an old owner neither keeps the main thread's steps on nor turns them off while the current batch is on
/// its way, also when the owner comes back (A, B, A). <see cref="Start"/>, <see cref="Land"/>, <see cref="Skip"/> and
/// <see cref="Renew"/> run on the main thread; <see cref="Stale"/> on the pool thread.
/// </summary>
public sealed class PredecodeBatches
{
    int generation;
    int inFlight;

    /// <summary>The current owner's results not landed yet (main thread).</summary>
    public int InFlight => inFlight;

    /// <summary>True while a current result is on its way (main thread).</summary>
    public bool Busy => inFlight > 0;

    /// <summary>A new owner: every batch started so far is stale, and none is on its way any more.</summary>
    public void Renew()
    {
        Interlocked.Increment(ref generation);
        inFlight = 0;
    }

    /// <summary>A batch of <paramref name="count"/> results for the current owner; its generation, which its pool loop and
    /// its results carry.</summary>
    public int Start(int count)
    {
        inFlight += count;
        return Volatile.Read(ref generation);
    }

    /// <summary>Whether the batch of generation <paramref name="batch"/> should stop (pool thread).</summary>
    public bool Stale(int batch) => Volatile.Read(ref generation) != batch;

    /// <summary>A result of generation <paramref name="batch"/> landed on the main thread: true to keep it (the batch is
    /// current, and one fewer is on its way), false to drop it.</summary>
    public bool Land(int batch)
    {
        if (batch != Volatile.Read(ref generation)) return false;
        if (inFlight > 0) inFlight--;
        return true;
    }

    /// <summary><paramref name="count"/> results of generation <paramref name="batch"/> its pool loop did not make (it
    /// stopped early): no longer on their way.</summary>
    public void Skip(int batch, int count)
    {
        if (batch != Volatile.Read(ref generation) || count <= 0) return;
        inFlight = System.Math.Max(0, inFlight - count);
    }
}
