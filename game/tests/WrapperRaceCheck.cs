using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/wrapper_race.tscn) that a native object has one C# object, whichever threads ask for it:
/// 1) handed: threads give one shader to materials of their own, read it back and drop the material, so that the shader's
///    last native reference comes and goes on every thread; each read must give the object the check holds;
/// 2) loaded: threads load the same cached shader at the same moment and drop it while the collector runs, so that they
///    meet a native object whose C# object was collected; all threads of a round must get one object, and the right one;
/// 3) scripted: as handed, for a class of our own on a counted one, whose C# object the script instance holds; the collector
///    runs beside it, as its handle must be strong again whenever native code references the object.
/// An engine that wraps the object twice stops the process here (the handle check of the engine's C# module) or hands out
/// a second object. Quits with 0 when all checks pass, else 1.
/// `-- --loaded` runs the second part alone, `-- --scripted` the third. `-- --cost` measures instead: ns of a read whose C#
/// object exists (a shader, a node, a class of our own on a shader) and of a last native reference given and taken, one
/// thread, the fastest and the median round.
/// </summary>
public partial class WrapperRaceCheck : Node
{
    const int Threads = 8, HandedSeconds = 8, LoadedSeconds = 8, ScriptedSeconds = 8;
    const string Code = "shader_type spatial;\nvoid fragment() { ALBEDO = vec3(0.5); }\n";

    public override void _Ready()
    {
        try
        {
            if (OS.GetCmdlineUserArgs().Contains("--cost")) { Cost(); GetTree().Quit(0); return; }
            var fails = new List<string>();
            bool loaded = OS.GetCmdlineUserArgs().Contains("--loaded"), scripted = OS.GetCmdlineUserArgs().Contains("--scripted");
            if (!loaded && !scripted) Handed(fails);
            if (!scripted) Loaded(fails);
            if (!loaded) Scripted(fails);
            foreach (var f in fails) GD.PrintErr("FAIL ", f);
            GD.Print(fails.Count == 0 ? "wrapper_race: OK" : $"wrapper_race: {fails.Count} FAILED");
            GetTree().Quit(fails.Count == 0 ? 0 : 1);
        }
        catch (Exception e)
        {
            GD.PrintErr("FAIL ", e);
            GetTree().Quit(1);
        }
    }

    static void Run(Action<int> body)
    {
        var threads = new Thread[Threads];
        for (int i = 0; i < Threads; i++)
        {
            int n = i;
            threads[i] = new Thread(() => body(n)) { IsBackground = true };
        }
        foreach (var t in threads) t.Start();
        foreach (var t in threads) t.Join();
    }

    static void Handed(List<string> fails)
    {
        var shader = new Shader { Code = Code };
        long reads = 0, nulls = 0, others = 0, thrown = 0;
        string first = null;
        var clock = Stopwatch.StartNew();
        Run(_ =>
        {
            while (clock.Elapsed.TotalSeconds < HandedSeconds)
            {
                try
                {
                    using var m = new ShaderMaterial();
                    m.Shader = shader;
                    var got = m.Shader;
                    Interlocked.Increment(ref reads);
                    if (got == null) Interlocked.Increment(ref nulls);
                    else if (!ReferenceEquals(got, shader)) Interlocked.Increment(ref others);
                }
                catch (Exception e)
                {
                    Interlocked.Increment(ref thrown);
                    Interlocked.CompareExchange(ref first, e.ToString(), null);
                }
            }
        });
        GD.Print($"handed: {reads} reads, {nulls} null, {others} another object, {thrown} exceptions");
        if (nulls + others + thrown > 0) fails.Add($"handed: {nulls} null, {others} another object, {thrown} exceptions; {first}");
        if (reads < 1000) fails.Add($"handed: only {reads} reads");
        GC.KeepAlive(shader);
    }

    // on its own, so that the waiting threads do not hold the shader: without optimization a method keeps what it had on the stack
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void LoadInto(Shader[] got, int n, string path) => got[n] = ResourceLoader.Load<Shader>(path);

    static void Loaded(List<string> fails)
    {
        const string path = "user://wrapper_race.gdshader";
        using (var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write)) f.StoreString(Code);
        var got = new Shader[Threads];
        long rounds = 0, nulls = 0, mixed = 0, wrong = 0, thrown = 0, natives = 0, wrappers = 0;
        ulong last = 0;
        var lastWrapper = new WeakReference<Shader>(null);
        string first = null;
        bool stop = false;
        var clock = Stopwatch.StartNew();
        // between two rounds nothing in C# holds the shader: the collector takes its C# object while the threads ask again
        using var barrier = new Barrier(Threads, _ =>
        {
            rounds++;
            if (got.Any(s => s == null)) nulls++;
            else if (got.Any(s => !ReferenceEquals(s, got[0]))) mixed++;
            else if (got[0].ResourcePath != path) wrong++;
            else
            {
                ulong id = got[0].GetInstanceId();
                if (id != last) natives++;
                last = id;
                if (!lastWrapper.TryGetTarget(out var w) || !ReferenceEquals(w, got[0])) { wrappers++; lastWrapper.SetTarget(got[0]); }
            }
            Array.Clear(got);
            // its finalizer then runs beside the next loads, also where the collector thread gets little time
            if (rounds % 64 == 0) GC.Collect();
            stop = clock.Elapsed.TotalSeconds >= LoadedSeconds;
        });
        bool collecting = true;
        long collections = 0;
        // full ones, as the object outlives a young one; with a pause: back to back they leave the loading threads no time
        var collector = new Thread(() =>
        {
            while (Volatile.Read(ref collecting)) { GC.Collect(); collections++; Thread.Sleep(1); }
        }) { IsBackground = true };
        collector.Start();
        Run(n =>
        {
            while (!Volatile.Read(ref stop))
            {
                try { LoadInto(got, n, path); }
                catch (Exception e)
                {
                    Interlocked.Increment(ref thrown);
                    Interlocked.CompareExchange(ref first, e.ToString(), null);
                }
                barrier.SignalAndWait();
            }
        });
        Volatile.Write(ref collecting, false);
        collector.Join();
        GD.Print($"loaded: {rounds} rounds, {collections} collections, {natives} native and {wrappers} C# objects, {nulls} null, {mixed} with two objects, {wrong} wrong, {thrown} exceptions");
        if (nulls + mixed + wrong + thrown > 0)
            fails.Add($"loaded: {nulls} null, {mixed} with two objects, {wrong} wrong, {thrown} exceptions; {first}");
        if (wrappers < 100) fails.Add($"loaded: only {wrappers} C# objects in {rounds} rounds");
        DirAccess.RemoveAbsolute(path);
    }

    /// <summary>A class of our own on a counted one: the engine holds its C# object in the script instance, not in a binding.</summary>
    partial class OwnShader : Shader { }

    static void Scripted(List<string> fails)
    {
        // two threads to an object: with more its count seldom falls to the C# object's own reference
        var own = Enumerable.Range(0, Threads / 2).Select(_ => new OwnShader { Code = Code }).ToArray();
        long reads = 0, nulls = 0, others = 0, thrown = 0;
        string first = null;
        bool collecting = true;
        var collector = new Thread(() =>
        {
            while (Volatile.Read(ref collecting)) { GC.Collect(0); Thread.Sleep(1); }
        }) { IsBackground = true };
        collector.Start();
        var clock = Stopwatch.StartNew();
        Run(n =>
        {
            var shader = own[n / 2];
            using var m = new ShaderMaterial();
            while (clock.Elapsed.TotalSeconds < ScriptedSeconds)
            {
                try
                {
                    m.Shader = shader;
                    var got = m.Shader;
                    m.Shader = null;
                    Interlocked.Increment(ref reads);
                    if (got == null) Interlocked.Increment(ref nulls);
                    else if (!ReferenceEquals(got, shader)) Interlocked.Increment(ref others);
                }
                catch (Exception e)
                {
                    Interlocked.Increment(ref thrown);
                    Interlocked.CompareExchange(ref first, e.ToString(), null);
                }
            }
        });
        Volatile.Write(ref collecting, false);
        collector.Join();
        GD.Print($"scripted: {reads} reads, {nulls} null, {others} another object, {thrown} exceptions");
        if (nulls + others + thrown > 0) fails.Add($"scripted: {nulls} null, {others} another object, {thrown} exceptions; {first}");
        if (reads < 1000) fails.Add($"scripted: only {reads} reads");
        GC.KeepAlive(own);
    }

    void Cost()
    {
        const int rounds = 15, n = 400_000;
        var shader = new Shader { Code = Code };
        using var material = new ShaderMaterial { Shader = shader };
        var alone = new Shader { Code = Code };
        using var other = new ShaderMaterial();
        var own = new OwnShader { Code = Code };
        using var owned = new ShaderMaterial { Shader = own };
        var ownAlone = new OwnShader { Code = Code };
        string Ns(Action body)
        {
            var t = new double[rounds];
            body();
            for (int r = 0; r < rounds; r++)
            {
                long at = Stopwatch.GetTimestamp();
                body();
                t[r] = Stopwatch.GetElapsedTime(at).TotalNanoseconds / n;
            }
            Array.Sort(t);
            return $"{t[0]:F1}/{t[rounds / 2]:F1}";
        }
        string read = Ns(() => { for (int i = 0; i < n; i++) _ = material.Shader; });
        string node = Ns(() => { for (int i = 0; i < n; i++) _ = GetParent(); });
        string turn = Ns(() => { for (int i = 0; i < n; i++) { other.Shader = alone; other.Shader = null; } });
        string ownRead = Ns(() => { for (int i = 0; i < n; i++) _ = owned.Shader; });
        string ownTurn = Ns(() => { for (int i = 0; i < n; i++) { other.Shader = ownAlone; other.Shader = null; } });
        GD.Print($"wrapper cost ns: shader {read} node {node} last reference {turn} own class {ownRead} its last reference {ownTurn}");
    }
}
