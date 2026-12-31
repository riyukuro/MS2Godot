using System.Threading.Tasks;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Ms2Godot;

/// <summary>
/// The client's part of <see cref="ShaderCacheClean"/>: decides at start (before the warm-up's stamp is rewritten), and runs the
/// clean once the graphics step is done, on a worker thread. A failure is one log line; a clean the game ended goes on at the
/// next start (its state is in user://shader-cache-clean.txt).
/// </summary>
static class ShaderCacheCleanup
{
    const string StatePath = "user://shader-cache-clean.txt";
    const string CachePath = "user://shader_cache";
    const string LeasePath = "user://shader-cache-users";

    static long cutoff, wall0, mono0, started;
    static string engine;
    static System.IDisposable lease;

    static string Global(string p) => ProjectSettings.GlobalizePath(p);
    static long Now() => System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>At start, before the stamp is rewritten: records the build in the ledger and holds this client's lease.</summary>
    public static void Observe(string key)
    {
        try
        {
            lease ??= ShaderCacheClean.Lease(Global(LeasePath));
            engine = ShaderCacheClean.Engine(key);
            long now = Now(), ticks = (long)Time.GetTicksMsec();
            long start = ShaderCacheClean.Start(ShaderCacheClean.ProcessStart(), now, ticks);
            (wall0, mono0) = (now, ticks);
            string stamp = FileAccess.FileExists("user://pipeline-warmup.txt") ? FileAccess.GetFileAsString("user://pipeline-warmup.txt") : null;
            string state = FileAccess.FileExists(StatePath) ? FileAccess.GetFileAsString(StatePath) : null;
            string root = Global(CachePath);
            var d = ShaderCacheClean.Observe(state, stamp, engine, start, now, c => ShaderCacheClean.Witness(root, c, now));
            if (d.State != (state ?? "")) Save(d.State);
            cutoff = d.CleanBefore;
            if (cutoff != 0) GD.Print($"shader cache clean: {d.Why}; earlier builds' folders go once the graphics step is done");
        }
        catch (System.Exception e) { GD.Print("shader cache clean: not decided, " + e.GetType().Name); cutoff = 0; }
    }

    static void Save(string text)
    {
        using var f = FileAccess.Open(StatePath, FileAccess.ModeFlags.Write);
        f?.StoreString(text);
    }

    /// <summary>The graphics step is done (its stamp is written): runs the pending clean, if any.</summary>
    public static void AfterStep()
    {
        long c = cutoff;
        if (c == 0 || System.Threading.Interlocked.Exchange(ref started, 1) != 0) return;
        (long w1, long m1) = (Now(), (long)Time.GetTicksMsec());
        string root = Global(CachePath), leases = Global(LeasePath), state = Global(StatePath);
        var own = lease;
        if (!ShaderCacheClean.ClockSteady(wall0, mono0, w1, m1)) { GD.Print("shader cache clean: skipped, the clock was set during this run"); return; }
        Task.Run(() => CleanWork(root, c, leases, own, state));
    }

    /// <summary>The clean on a pool thread: System.IO only, and GD.Print (thread-safe) for the one result line.</summary>
    static void CleanWork(string root, long cutoffUnix, string leases, System.IDisposable own, string state)
    {
        try
        {
            var r = ShaderCacheClean.Run(root, cutoffUnix, Now(), () => ShaderCacheClean.OthersRunning(leases, own));
            GD.Print(r.ToString());
            if (r.Deferred) return; // another client runs: the next start tries again
            // done or given up (in doubt): the pending line goes, whatever was kept or failed (the next engine change takes the rest)
            string text = System.IO.File.ReadAllText(state);
            var s = ShaderCacheClean.State.Parse(text);
            s.Pending = null;
            System.IO.File.WriteAllText(state, s.ToString());
        }
        catch (System.Exception e) { GD.Print("shader cache clean: failed, " + e.GetType().Name); }
    }
}
