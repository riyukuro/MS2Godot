using System.Linq;
using Godot;
using Ms2.Avm2;
using Ms2.UiGen;

namespace Ms2Godot;

/// <summary>
/// The UI code built from the player's own client (<see cref="UiGenerator"/>): the UI movies' ActionScript translated to
/// C# and compiled into user://uigen/KEY/Ms2.UiCode.dll, where KEY is the Gfx.m2d hash with the translator version. It is
/// built on the first launch with a new Gfx.m2d (the setup screen) and loaded at startup; without it the movies run in
/// the interpreter. Nothing of it is in the repo. The other per-install files (<see cref="DataCache"/>) are under the
/// same folder; the client files' hashes are remembered in one stamp file per path, so two client folders keep theirs.
/// </summary>
public static class UiCode
{
    const string Root = "user://uigen";
    /// <summary>The folder of <see cref="Root"/> on disk, read from the engine once (the setup step reads it again on its worker
    /// thread, which makes no engine call: <see cref="SetupScreen"/> reads it first on the main thread).</summary>
    public static string RootPath => rootPath ??= ProjectSettings.GlobalizePath(Root);
    static string rootPath;
    static volatile bool loaded;
    static bool said;
    static (int Blocks, string From) code;
    static readonly object loading = new();
    static string failedFor;   // the data folder whose UI code did not load: said once, not tried again in this process

    static readonly System.Lazy<Ms2.Formats.Cache.Stamps> stamps = new(() => new(System.IO.Path.Combine(RootPath, "stamps.tsv")));

    /// <summary>The hashes of the client files the per-install files are built from (each file hashed once, then by its stamp).</summary>
    public static Ms2.Formats.Cache.Stamps Stamps => stamps.Value;

    /// <summary>The assembly path for a data folder (hashes Gfx.m2d the first time; then its stamp).</summary>
    public static string DllPath(string dataDir) =>
        System.IO.Path.Combine(RootPath, UiGenerator.KeyOf(Stamps.Hash(System.IO.Path.Combine(dataDir, "Resource", "Gfx.m2d"))), UiGenerator.DllName);

    /// <summary>The assembly for this data folder is built, and is whole (<see cref="UiCodeFile.Whole"/>: read through once a launch).</summary>
    public static bool Built(string dataDir) => UiCodeFile.Whole(DllPath(dataDir));

    /// <summary>Loads the built assembly once; false when there is none or it does not load (logged once). The movies then
    /// run in the interpreter: every window that calls this goes on, so it never throws.</summary>
    public static bool Load(string dataDir)
    {
        if (!Bring(dataDir)) return false;
        if (said) return true;
        said = true;
        // render thread: the thread model in use (docs/render-thread.md); on the main thread, safe draws here, separate does not
        string renderThread = RenderingServer.IsOnRenderThread() ? "safe" : "separate";
        GD.Print($"UI code: {code.Blocks} blocks from {code.From}; libraries: {Precompiled.Describe(OS.IsStdOutVerbose() || Ms2Godot.Ui.PerfLog.On)}; render thread: {renderThread}; gc: {GcName}");
        return true;
    }

    /// <summary><see cref="Load"/> without its log line, on any thread: the setup's worker brings the code in (its files are read
    /// whole to check them, 40 to 110 ms), so the first window that asks finds it loaded. <see cref="RootPath"/> and
    /// <see cref="Precompiled.AssemblyDirs"/> are read on the main thread first.</summary>
    internal static bool Bring(string dataDir)
    {
        if (loaded) return true;
        lock (loading) return loaded || BringNow(dataDir);
    }

    static bool BringNow(string dataDir)
    {
        if (failedFor != null && failedFor == dataDir) return false;
        // MS2_PERF_INTERP (with MS2_PERF): run the movies interpreted, to time them against the translated code
        if (Ms2Godot.Ui.PerfLog.On && !string.IsNullOrEmpty(TestHooks.Env(Hook.PERF_INTERP))) return false;
        string dll;
        try { dll = DllPath(dataDir); }
        catch (System.Exception e) { failedFor = dataDir; EngineCalls.Warn($"UI code: {e.GetType().Name}: {e.Message}"); return false; }
        if (!System.IO.File.Exists(dll)) return false;
        // its precompiled image when the setup step made it (Precompiled.Compile): the same assembly, without the JIT
        int n = UiCodeFile.Load(dll, Precompiled.ImageOf, typeof(UiCode).Assembly.ManifestModule.ModuleVersionId.ToString("N"), EngineCalls.Warn, out var from);
        if (from == null) { failedFor = dataDir; return false; }
        code = (n, from);
        return loaded = true;
    }

    /// <summary>The garbage collector the runtime runs (docs/satori-gc.md): "satori" when the export carries the Satori
    /// runtime files, which add the SatoriGC entry to the GC's configuration (SatoriGC::EnumerateConfigurationValues),
    /// else "stock".</summary>
    public static string GcName => gcName ??= System.GC.GetConfigurationVariables().ContainsKey("SatoriGC") ? "satori" : "stock";
    static string gcName;

    /// <summary>Puts Satori into its low latency mode at start-up (docs/satori-gc.md): its full collections then do not
    /// move objects, which stops every thread for a time that grows with the heap (310 and 375 ms in two combat runs), and
    /// move a few sparse regions at a time instead. The heap's free gaps then add up (2 GB in an hour) until a field load
    /// compacts it (<see cref="CompactUnderCover"/>), so without that compaction (<c>MS2_GC_COMPACT_ON_LOAD=0</c>) the game
    /// keeps the runtime's default mode, as it does with <c>MS2_GC_LATENCY=interactive</c>. The stock GC keeps its default.</summary>
    public static void ApplyGcLatency()
    {
        if (GcName != "satori" || System.Environment.GetEnvironmentVariable("MS2_GC_LATENCY") == "interactive"
            || System.Environment.GetEnvironmentVariable("MS2_GC_COMPACT_ON_LOAD") == "0") return;
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
    }

    /// <summary>Satori in its low latency mode moves no objects in its full collections, so the heap's free gaps add up over
    /// the play (docs/satori-gc.md). A field load ends with one blocking collection that moves objects while the loading
    /// screen still covers the field (large objects, 32 KB and up, have their own regions, which Satori never moves; the
    /// regions of dead ones are freed and given back): the next field starts from a compact heap and its pauses fall where
    /// no frame of play is drawn. Off in Satori's default mode (its full collections compact on their own).
    /// On the stock GC (the fallback, and the mobile builds) too: its full collections never move the large object heap, so
    /// the dead tables, buffers and documents of a load leave holes there the heap keeps (about 300 MB committed
    /// after one warp out of the first town and back); the same collection compacts it. <c>MS2_GC_COMPACT_ON_LOAD=0</c> turns it off,
    /// and <c>always</c> runs it at every load, not only when memory has grown (<see cref="Ms2.Ui.LoadMemory"/>).</summary>
    public static bool CompactsUnderCover => compactsUnderCover ??= (GcName == "stock"
            || System.Runtime.GCSettings.LatencyMode is System.Runtime.GCLatencyMode.SustainedLowLatency or System.Runtime.GCLatencyMode.LowLatency)
        && System.Environment.GetEnvironmentVariable("MS2_GC_COMPACT_ON_LOAD") != "0";
    static bool? compactsUnderCover;

    /// <summary>The least memory a <see cref="CompactUnderCover"/> has left (<see cref="Ms2.Ui.LoadMemory.Least"/>).</summary>
    static Ms2.Ui.LoadMemory.State? compacted;

    static Ms2.Ui.LoadMemory.State MemoryNow()
    {
        using var mem = OS.GetMemoryInfo();
        long Of(string key) => mem.TryGetValue(key, out var v) ? System.Math.Max(0, v.AsInt64()) : 0;
        return new(System.Math.Max(System.GC.GetTotalMemory(false), System.GC.GetGCMemoryInfo().TotalCommittedBytes), System.Environment.WorkingSet,
            Of("physical"), Ms2.Ui.LoadMemory.FreeRam(Of("free"), ProcMemInfo()), OS.HasFeature("mobile"));
    }

    /// <summary>The RAM programs could still take (<see cref="Ms2.Ui.LoadMemory.FreeRam"/>); 0 when it is not known.</summary>
    internal static long AvailableMemory() => MemoryNow().Available;

    /// <summary>The text of /proc/meminfo; null on a system without one, empty where it may not be read.</summary>
    static string ProcMemInfo()
    {
        if (!System.OperatingSystem.IsLinux() && !System.OperatingSystem.IsAndroid()) return null;
        try { return System.IO.File.ReadAllText("/proc/meminfo"); }
        catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException) { return ""; }
    }

    /// <summary>The collection of <see cref="CompactsUnderCover"/>, run by the field load under its loading screen when memory has
    /// grown since the last one, or there is little of it (<see cref="Ms2.Ui.LoadMemory"/>). Every other load starts a full
    /// collection in the background instead: it moves nothing and hardly stops the game, and without it the garbage of several
    /// loads lies there together (0.4 GB of heap, 0.07 GB of video memory). The blocking one is an
    /// aggressive one: a forced one decommits nothing itself (0.8 to 0.9 GB over the heap right after it, on average), and
    /// Satori's trimmer then keeps memory committed up to the next full collection's budget (twice the live heap,
    /// SatoriRecycler::GetTrimBudget); an aggressive collection gives every free granule back before the threads restart
    /// (SatoriTrimmer::TrimNow; 0.33 GB over the heap is left). It takes the same time. (Satori has no large object heap
    /// compaction mode: SatoriGC::SetLOHCompactionMode does nothing.) On the stock GC an aggressive collection also
    /// compacts the large object heap and decommits what it frees. Prints its time, the managed memory and resident
    /// memory before and after, and the heap and committed memory after. (The memory info of the collection before this one
    /// says nothing about now, and Satori reports no fragmentation.)</summary>
    public static void CompactUnderCover(string field)
    {
        Ms2.Formats.Text.TableXml.LetGoSpares();
        if (!CompactsUnderCover) return;
        var now = MemoryNow();
        if (!Ms2.Ui.LoadMemory.Collects(now, compacted) && System.Environment.GetEnvironmentVariable("MS2_GC_COMPACT_ON_LOAD") != "always")
        {
            GD.Print($"gc: not compacted under the loading screen of {field}: heap {now.Heap >> 20} MB (least {compacted.Value.Heap >> 20}, may grow by {Ms2.Ui.LoadMemory.Room(now) >> 20}), rss {now.Resident >> 20} MB (least {compacted.Value.Resident >> 20}), free RAM {now.Available >> 20} MB");
            // Here and not once the load has ended: its short stops then fall into the first frames of play (every second load, up to 77 ms)
            System.GC.Collect(2, System.GCCollectionMode.Forced, blocking: false);
            LargeArrayHoles.GiveBack();     // Mono has collected by now: it knows no collection in the background that is asked for
            heldAfterCover = System.GC.GetTotalMemory(false);
            return;
        }
        long heldBefore = System.GC.GetTotalMemory(false);
        long rssBefore = System.Environment.WorkingSet;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        System.GC.Collect(2, System.GCCollectionMode.Aggressive, blocking: true, compacting: true);
        long holes = LargeArrayHoles.GiveBack();
        double ms = sw.Elapsed.TotalMilliseconds;
        heldAfterCover = System.GC.GetTotalMemory(false);
        var after = System.GC.GetGCMemoryInfo();
        compacted = Ms2.Ui.LoadMemory.Least(MemoryNow(), compacted);
        GD.Print($"gc: compacted under the loading screen of {field} in {ms:0.0} ms: managed {heldBefore >> 20} -> {System.GC.GetTotalMemory(false) >> 20} MB, "
            + $"heap {after.HeapSizeBytes >> 20} MB, committed {after.TotalCommittedBytes >> 20} MB, "
            + $"rss {rssBefore >> 20} -> {System.Environment.WorkingSet >> 20} MB, compacted {after.Compacted}"
            + (holes > 0 ? $", holes given back {holes >> 20} MB" : ""));
    }

    /// <summary>Phones, when the field before this one is freed and the new one is not built yet: what only the old field's C# objects
    /// held goes now, before the new field's memory comes on top. Mono would collect it at the load's end at the earliest. The first
    /// collection lets the materials and nodes go, the second the textures and meshes only they held.</summary>
    public static void CollectBeforeLoad(string field)
    {
        if (!System.OperatingSystem.IsAndroid()) return;
        long before = System.GC.GetTotalMemory(false), rss = System.Environment.WorkingSet;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        System.GC.Collect(2, System.GCCollectionMode.Forced, blocking: true);
        System.GC.WaitForPendingFinalizers();
        double first = sw.Elapsed.TotalMilliseconds;
        System.GC.Collect(2, System.GCCollectionMode.Forced, blocking: true);
        System.GC.WaitForPendingFinalizers();
        long holes = LargeArrayHoles.GiveBack();
        GD.Print($"gc: collected before the load of {field} in {sw.Elapsed.TotalMilliseconds:0} ms (the first {first:0}): managed {before >> 20} -> {System.GC.GetTotalMemory(false) >> 20} MB, "
            + $"rss {rss >> 20} -> {System.Environment.WorkingSet >> 20} MB, holes given back {holes >> 20} MB");
    }

    /// <summary>What the load may leave behind its own collection before <see cref="CollectBeforePlay"/> collects once more.</summary>
    const long LeftByTheLoad = 32L << 20;
    static long heldAfterCover;

    /// <summary>Phones, in the last frame the loading screen covers: what the npcs' models and the effects left since
    /// <see cref="CompactUnderCover"/> goes now. Mono would keep it until its next collection, which comes in play.</summary>
    public static void CollectBeforePlay()
    {
        if (!System.OperatingSystem.IsAndroid()) return;
        long before = System.GC.GetTotalMemory(false);
        if (before - heldAfterCover < LeftByTheLoad) return;
        long rss = System.Environment.WorkingSet;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        System.GC.Collect(2, System.GCCollectionMode.Forced, blocking: true);
        long holes = LargeArrayHoles.GiveBack();
        GD.Print($"gc: collected before the field shows in {sw.Elapsed.TotalMilliseconds:0.0} ms: managed {before >> 20} -> {System.GC.GetTotalMemory(false) >> 20} MB, "
            + $"rss {rss >> 20} -> {System.Environment.WorkingSet >> 20} MB, holes given back {holes >> 20} MB");
    }

    /// <summary>Builds the assembly (a worker thread), then removes the per-install files no client on file is for.</summary>
    public static UiGenerator.Result Build(string dataDir, ServerFolders servers, System.Action<string, double> progress)
    {
        // the build reads every movie of Gfx.m2d: its bytes are hashed again first, so the folder is the one of the file as it is
        Stamps.Hash(System.IO.Path.Combine(dataDir, "Resource", "Gfx.m2d"), reread: true);
        var dll = DllPath(dataDir);
        var r = UiGenerator.Build(dataDir, dll, null, progress, Precompiled.AssemblyDirs());
        if (r.Ok) Prune(dataDir, servers);
        return r;
    }

    /// <summary>How recently written a folder <see cref="Prune"/> leaves alone.</summary>
    public static System.TimeSpan PruneGrace = System.TimeSpan.FromMinutes(10);

    static Ms2.Formats.Cache.FolderUse FoldersUsed => new(System.IO.Path.Combine(RootPath, "folders.tsv"));

    /// <summary>Where the folders stand that a start can play with: the server list's file, and the common folder.</summary>
    public readonly record struct ServerFolders(string List, string Common);

    /// <summary>Those folders; null when the list cannot be read.</summary>
    static System.Collections.Generic.List<string> WantedFolders(ServerFolders servers)
    {
        var list = Ms2.Ui.Launch.ServerList.Load(servers.List);
        return list.Lost ? null : list.Entries.Select(e => e.Files).Append(servers.Common).ToList();
    }

    /// <summary>The hash of the file a folder's preparation is made of.</summary>
    static string[] HashesOf(string dataDir) =>
        Ms2.Formats.Pack.PackSet.ResolveFile(dataDir, "Resource/Gfx.m2d") is { } gfx ? new[] { Stamps.Hash(gfx) } : System.Array.Empty<string>();

    /// <summary>The setup step's last work (a worker): notes that the game runs with this folder, and removes what was prepared for one
    /// that no server uses any more.</summary>
    internal static void NoteUse(string dataDir, ServerFolders servers)
    {
        var used = FoldersUsed;
        used.Note(dataDir, HashesOf(dataDir), System.DateTime.UtcNow, System.Environment.ProcessId);
        if (used.AnyToGo(WantedFolders(servers), System.DateTime.UtcNow)) Prune(dataDir, servers);
    }

    /// <summary>
    /// Removes the folders under user://uigen built for client files that are no longer there or have changed (no stamp
    /// line's hash names them) or by another translator version; those of every client folder still on disk stay, and so
    /// does a folder written in the last <see cref="PruneGrace"/> (another game process may be building it, its stamp line
    /// not saved yet). The folder of a saved server keeps its own while its disk is away, and one that no server has any more loses it
    /// after <see cref="Ms2.Formats.Cache.FolderUse.Grace"/>.
    /// </summary>
    public static void Prune(string dataDir, ServerFolders servers)
    {
        if (!System.IO.Directory.Exists(RootPath)) return;
        var used = FoldersUsed;
        var (wanted, now) = (WantedFolders(servers), System.DateTime.UtcNow);
        var kept = used.Keep(Stamps.Known(), dataDir, HashesOf(dataDir), wanted, now);
        bool all = true;
        foreach (var d in System.IO.Directory.GetDirectories(RootPath))
        {
            var name = System.IO.Path.GetFileName(d);
            bool stays = UiGenerator.HashOfKey(name) is { } gfx && kept.Has(gfx);
            if (!stays && !Ms2.Formats.Cache.CacheStore.RecentlyTouched(d, PruneGrace))
                try { System.IO.Directory.Delete(d, true); } catch (System.Exception e) { all = false; EngineCalls.Warn($"per-install files: {d}: {e.Message}"); }
        }
        if (all) used.Forget(wanted, now);      // else the rest goes at the next start
        try { System.IO.File.Delete(System.IO.Path.Combine(RootPath, "gfx-stamp.txt")); } catch (System.IO.IOException) { }   // the stamp file of the first layout
    }
}
