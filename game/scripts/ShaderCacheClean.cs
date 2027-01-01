using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Ms2Godot;

/// <summary>
/// Removes the engine's shader cache files that no engine build can use any more (user://shader_cache). The engine files its
/// compiled shaders as shader_cache/&lt;class&gt;/&lt;group, 64 hex&gt;/&lt;sha1&gt;.&lt;api&gt;.cache, and the group's name is a hash that contains the
/// engine's version hash: a build with another engine commit reads and writes other group folders for every class, so the
/// folders of one build are the unit that is used or unused. Reads leave no trace (no access time is kept), so the client cannot
/// tell which files of the running build it still needs: it never removes inside a folder of the running build.
/// <para>
/// The rule: the first time this install runs an engine build it has not run before, every group folder (and every file in it)
/// whose last change is before that build's process started belongs to an earlier build. The running build's folders are made
/// when its renderer starts, which is after its process started and before any client script runs. A <b>ledger</b> of every
/// build ever run on this install (<c>seen</c> lines) keeps a return to an earlier build (A, B, A) from reading as a new one: its own
/// folders are older than this start. The state file (user://shader-cache-clean.txt) also holds the one pending clean (its build and the
/// moment its process started), so a clean the game ended goes on at the next start. When in doubt nothing is removed: a clock that
/// has moved, an unknown history, a folder of the running build that looks older than the cutoff, another client running.
/// Godot-free: tests drive it with made-up folders.
/// </para>
/// </summary>
public static class ShaderCacheClean
{
    /// <summary>What the cutoff goes back before the process start, for file times that are coarse (FAT keeps 2 s) and a start time
    /// that is not exact.</summary>
    public const int MarginSeconds = 10;

    /// <summary>How many builds the ledger keeps; past it nothing is cleaned (a build dropped from the ledger could read as new).</summary>
    public const int MaxSeen = 256;

    static readonly Regex ClassName = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled);
    static readonly Regex GroupName = new("^[0-9a-f]{64}$", RegexOptions.Compiled);
    static readonly Regex FileName = new(@"^[0-9a-f]{40}\.[a-z0-9_]+\.cache$", RegexOptions.Compiled);

    /// <summary>The engine build of a warm-up key: the last field of its device part (<see cref="PipelineWarmupStamp.Device"/>).</summary>
    public static string Engine(string key)
    {
        string d = PipelineWarmupStamp.Device(key);
        int i = d.LastIndexOf(" | ", StringComparison.Ordinal);
        return (i < 0 ? "" : d[(i + 3)..]).Trim();
    }

    /// <summary>The engine builds the lines of a warm-up stamp name.</summary>
    static IEnumerable<string> StampEngines(string stamp) =>
        (stamp ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Select(Engine).Where(e => e.Length > 0);

    /// <summary>The state file's content.</summary>
    public sealed class State
    {
        public List<string> Seen = new();
        public string Pending;
        public long PendingSince;

        public static State Parse(string text)
        {
            var s = new State();
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string[] w = raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (w.Length == 2 && w[0] == "seen" && !s.Seen.Contains(w[1])) s.Seen.Add(w[1]);
                else if (w.Length == 3 && w[0] == "pending" && long.TryParse(w[2], out long t)) (s.Pending, s.PendingSince) = (w[1], t);
            }
            return s;
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            foreach (string e in Seen) sb.Append("seen ").Append(e).Append('\n');
            if (Pending != null) sb.Append("pending ").Append(Pending).Append(' ').Append(PendingSince).Append('\n');
            return sb.ToString();
        }
    }

    /// <summary>What a start finds. <see cref="State"/> is the new text of the state file; <see cref="CleanBefore"/> is the cutoff
    /// (Unix seconds) of the clean to run once the graphics step is done, 0 for none.</summary>
    public readonly record struct Decision(string State, long CleanBefore, string Why);

    /// <summary>
    /// Decides at start, before the stamp is rewritten. <paramref name="engine"/> is the running build, <paramref name="processStart"/> and
    /// <paramref name="now"/> are Unix seconds (the start of this process; -1 when it is unknown), <paramref name="witness"/> tells
    /// whether the shader cache shows a folder of the running build at or after the cutoff it is given.
    /// </summary>
    public static Decision Observe(string state, string stamp, string engine, long processStart, long now, Func<long, bool> witness)
    {
        var s = State.Parse(state);
        bool ledger = s.Seen.Count > 0;
        bool known = s.Seen.Contains(engine);
        bool stampKnown = StampEngines(stamp).Any();
        bool stampHasEngine = StampEngines(stamp).Contains(engine);
        long cutoff = processStart - MarginSeconds;

        // a pending clean belongs to the build that started it, and only that build may go on with it
        long resume = 0;
        string why;
        if (s.Pending != null && (s.Pending != engine || !known)) s.Pending = null;
        if (engine.Length == 0) return new Decision(s.ToString(), 0, "no engine build in the key");

        if (known)
        {
            if (s.Pending == engine)
            {
                if (now < s.PendingSince) { s.Pending = null; why = "clock before the pending cutoff, dropped"; }
                else { resume = s.PendingSince; why = "resumes the clean the last start did not finish"; }
            }
            else why = "build seen before";
            return new Decision(s.ToString(), resume, why);
        }

        // a build this install has not run before
        if (s.Seen.Count >= MaxSeen) { s.Pending = null; return new Decision(s.ToString(), 0, "ledger full"); }
        bool proven = ledger || stampKnown && !stampHasEngine;
        if (!ledger) foreach (string e in StampEngines(stamp)) if (!s.Seen.Contains(e)) s.Seen.Add(e);
        s.Seen.Add(engine);
        s.Pending = null;
        if (!proven) return new Decision(s.ToString(), 0, "no ledger and the stamp does not show an earlier build: nothing cleaned");
        if (processStart <= 0 || now < processStart) return new Decision(s.ToString(), 0, "process start or clock not trusted");
        if (!witness(cutoff)) return new Decision(s.ToString(), 0, "no folder of the running build at or after the cutoff");
        (s.Pending, s.PendingSince) = (engine, cutoff);
        return new Decision(s.ToString(), cutoff, "new build");
    }

    /// <summary>The result of a clean.</summary>
    public sealed class Result
    {
        public int Files, Folders, Kept, Failed;
        public long Bytes;
        public bool Deferred, Skipped;
        public string Why;
        public double Milliseconds;
        public override string ToString() => Skipped || Deferred
            ? $"shader cache clean: {(Deferred ? "deferred" : "skipped")}, {Why}"
            : $"shader cache clean: removed {Files} files ({Bytes / 1048576.0:0.0} MB) and {Folders} folders of earlier engine builds in {Milliseconds:0} ms, kept {Kept}, failed {Failed}";
    }

    static bool IsLink(FileSystemInfo i) => (i.Attributes & FileAttributes.ReparsePoint) != 0 || i.LinkTarget != null;

    /// <summary>Whether the cache has a group folder changed in [<paramref name="cutoff"/>, <paramref name="now"/> + 60 s]: a folder of
    /// the running build (made by its renderer, or filled since). Without one the cutoff may be wrong.</summary>
    public static bool Witness(string root, long cutoff, long now)
    {
        try
        {
            if (!Directory.Exists(root)) return false;
            foreach (var cls in new DirectoryInfo(root).EnumerateDirectories())
            {
                if (IsLink(cls) || !ClassName.IsMatch(cls.Name) || cls.Name.EndsWith("GLES3", StringComparison.Ordinal)) continue;
                foreach (var g in cls.EnumerateDirectories())
                {
                    if (IsLink(g) || !GroupName.IsMatch(g.Name)) continue;
                    long t = new DateTimeOffset(g.LastWriteTimeUtc).ToUnixTimeSeconds();
                    if (t >= cutoff && t <= now + 60) return true;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return false;
    }

    /// <summary>
    /// Removes the files of the group folders under <paramref name="root"/> that were last changed before <paramref name="cutoff"/>
    /// (Unix seconds), each file by itself and then its empty folder: never a recursive delete, never through a link, only names
    /// of the engine's pattern. A folder with a file that is not the engine's, a file that is too new or one that cannot be removed
    /// keeps what it holds. <paramref name="clientsRunning"/> is checked first: another client of this folder running defers it.
    /// </summary>
    public static Result Run(string root, long cutoff, long now, Func<bool> clientsRunning = null)
    {
        var r = new Result();
        var sw = Stopwatch.StartNew();
        try
        {
            if (cutoff <= 0 || now < cutoff) { r.Skipped = true; r.Why = "the clock is before the cutoff"; return r; }
            if (!Directory.Exists(root)) { r.Skipped = true; r.Why = "no cache folder"; return r; }
            if (!Witness(root, cutoff, now)) { r.Skipped = true; r.Why = "no folder of the running build at or after the cutoff"; return r; }
            if (clientsRunning?.Invoke() == true) { r.Deferred = true; r.Why = "another client is running"; return r; }
            foreach (var cls in new DirectoryInfo(root).EnumerateDirectories().ToList())
            {
                if (IsLink(cls) || !ClassName.IsMatch(cls.Name) || cls.Name.EndsWith("GLES3", StringComparison.Ordinal)) continue;
                foreach (var g in cls.EnumerateDirectories().ToList())
                {
                    if (IsLink(g) || !GroupName.IsMatch(g.Name)) continue;
                    CleanGroup(g, cutoff, r);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            r.Failed++;
            r.Why = e.GetType().Name;
        }
        r.Milliseconds = sw.Elapsed.TotalMilliseconds;
        return r;
    }

    static void CleanGroup(DirectoryInfo g, long cutoff, Result r)
    {
        // a folder changed since the cutoff is the running build's (or a later one's): all of it stays
        if (new DateTimeOffset(g.LastWriteTimeUtc).ToUnixTimeSeconds() >= cutoff) { r.Kept++; return; }
        bool all = true;
        foreach (var f in g.EnumerateFileSystemInfos().ToList())
        {
            if (f is DirectoryInfo || IsLink(f) || !FileName.IsMatch(f.Name) || new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeSeconds() >= cutoff) { all = false; r.Kept++; continue; }
            try
            {
                long len = ((FileInfo)f).Length;
                f.Delete();
                r.Files++;
                r.Bytes += len;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { all = false; r.Failed++; }
        }
        if (!all) return;
        try
        {
            g.Delete(false);
            r.Folders++;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { r.Failed++; }
    }

    // ---- clients running: one lease file each, held open without sharing -------------------------------------------------

    /// <summary>Takes this client's lease in <paramref name="dir"/> (a file held open without sharing, gone when the client ends or
    /// crashes); null when it cannot be made. Dispose it at the end.</summary>
    public static IDisposable Lease(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, Environment.ProcessId + "-" + DateTime.UtcNow.Ticks + ".lease");
            return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Whether a lease besides <paramref name="own"/> is held: a file that cannot be opened is another client's. A stale one
    /// (its client crashed) opens, and is removed. When the folder cannot be read, one is assumed (when in doubt, no clean).</summary>
    public static bool OthersRunning(string dir, IDisposable own)
    {
        try
        {
            if (!Directory.Exists(dir)) return false;
            string ownName = (own as FileStream)?.Name;
            foreach (string p in Directory.EnumerateFiles(dir, "*.lease").ToList())
            {
                if (p == ownName) continue;
                try
                {
                    using var s = new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                }
                catch (FileNotFoundException) { }
                catch (IOException) { return true; }
                catch (UnauthorizedAccessException) { return true; }
            }
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>Whether the wall clock has kept pace with a monotonic one between two samples (seconds, milliseconds): a clock that was
    /// set meanwhile (by hand or by time sync) cannot be trusted to place file times against a cutoff.</summary>
    public static bool ClockSteady(long wall0, long mono0Ms, long wall1, long mono1Ms) =>
        Math.Abs(wall1 - wall0 - (mono1Ms - mono0Ms) / 1000) <= 5;

    /// <summary>This process's start, Unix seconds; -1 when it cannot be read (on a phone the /proc read can fail in any way).</summary>
    public static long ProcessStart()
    {
        try
        {
            using var p = Process.GetCurrentProcess();
            return new DateTimeOffset(p.StartTime.ToUniversalTime()).ToUnixTimeSeconds();
        }
        catch (Exception) { return -1; }
    }

    /// <summary>
    /// The start the cutoff is taken from: the earlier of the process start and the engine's own start (now minus its tick count,
    /// which lies before the renderer made its folders); the engine's alone when the process start is unknown or not positive;
    /// -1 when neither is usable. An earlier start only keeps more files, never fewer.
    /// </summary>
    public static long Start(long processStart, long now, long engineTicksMs)
    {
        long engine = engineTicksMs >= 0 ? now - engineTicksMs / 1000 : -1;
        if (engine <= 0) return processStart > 0 ? processStart : -1;
        return processStart > 0 ? Math.Min(processStart, engine) : engine;
    }
}
