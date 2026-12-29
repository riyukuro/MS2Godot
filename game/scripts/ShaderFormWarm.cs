using System;
using System.Collections.Generic;
using System.Threading;
using Godot;

namespace Ms2Godot;

/// <summary>
/// Compiles every shader form of the list (<see cref="ShaderFormList"/>) and the strips' and bars' own shaders for the vertex
/// formats they are drawn from, on workers, so the engine's shader cache and the driver's hold them before anything of play
/// asks (setup's <see cref="PipelineWarmup"/>). The most used forms go first. It keeps no shader at its end: in play a form is translated
/// again by whoever loads its model (<see cref="ShaderStore.Ready"/>), and finds the compiled ones in the caches.
/// The renderer's pipelines depend on what it has drawn so far (its shadow and depth passes), so it runs after a field was drawn.
/// </summary>
internal sealed class ShaderFormWarm
{
    // Form: its text is made by the worker that compiles it, so not all of them are in memory at once
    List<(string Name, string Code, ShaderFormList.Form Form, ulong[] Formats, uint Layer)> work = new();
    int next = -1, done, running, working;
    // the shaders of the forms another pass draws, until no pipeline is being compiled (LetGoHeld)
    readonly System.Collections.Concurrent.ConcurrentBag<Shader> held = new();
    // how many such forms are at the list's start and not done; the forms after them wait until their shaders are let go
    int layered;
    readonly ManualResetEventSlim letGo = new(false);
    volatile bool stop;
    volatile int keep = int.MaxValue;
    readonly ManualResetEventSlim go = new(true);
    readonly int workers = Math.Clamp(System.Environment.ProcessorCount - 1, 2, 16);
    readonly bool times;
    /// <summary>How long setup may run before the rest of the list goes on beside the login (<see cref="ShaderFormRest"/>).</summary>
    internal readonly double SetupMs = 45000;

    /// <summary>The shaders to compile, and how many are.</summary>
    internal int Total => work.Count;
    internal int Done => Volatile.Read(ref done);
    /// <summary>All workers have ended.</summary>
    internal bool Finished => Volatile.Read(ref running) == 0;
    /// <summary>They have ended with nothing left to do, not by <see cref="Stop"/> or the quit.</summary>
    internal bool Complete => Finished && Done == Total;
    /// <summary>The time from the start to the last worker's end.</summary>
    internal double Milliseconds { get; private set; }

    /// <summary>The shaders not in the list, made by a class of their own from one text and drawn from its own meshes.</summary>
    static IEnumerable<(string Name, string Code, ulong[] Formats)> Own()
    {
        foreach (var (name, code) in Net.SwooshEffect.ShaderForms()) yield return (name, code, Net.SwooshEffect.Formats);
        ulong[] primitive = { Net.EffectInstance.QuadFormat };
        foreach (var (name, code) in World.AoeTelegraphProjector.ShaderForms()) yield return (name, code, primitive);
        foreach (var (name, code) in Net.CombatLayer.ShaderForms()) yield return (name, code, primitive);
    }

    internal ShaderFormWarm()
    {
        ModelBuilder.LoadShaderFiles();   // on the main thread: the workers make the texts from them
        ModelBuilder.FieldFormCode("");
        foreach (var (name, code, formats) in Own()) work.Add((name, code, null, formats, 0));
        foreach (var form in ShaderFormList.Load())
        {
            // an effect form's text comes from the builders' whole list, which is let go below
            string code = form.Family == "effect" ? ShaderFormList.Code(form) : null;
            if (code != null || form.Family != "effect") work.Add((form.Key, code, form, form.Formats, form.Layer));
        }
        ShaderFormList.Forget();
        // the ones another pass draws first: nothing tells when they are compiled, so the rest gives them the time
        var ordered = new List<(string, string, ShaderFormList.Form, ulong[], uint)>(work.Count);
        ordered.AddRange(work.FindAll(static w => w.Layer != 0));
        ordered.AddRange(work.FindAll(static w => w.Layer == 0));
        work = ordered;
        if (TestHooks.Env(Hook.SHADER_FORMS)?.Split(',') is { Length: 2 or 3 } asked)
        {
            workers = asked[0].ToInt();
            if (asked[1].ToInt() < work.Count) work.RemoveRange(asked[1].ToInt(), work.Count - asked[1].ToInt());
            if (asked.Length == 3) SetupMs = asked[2].ToInt();
            times = true;
        }
    }

    /// <summary>Starts the workers. The engine compiles on threads of its own; a worker translates a form and waits for it.</summary>
    internal void Start()
    {
        long since = System.Diagnostics.Stopwatch.GetTimestamp();
        running = working = workers;
        layered = work.FindAll(static w => w.Layer != 0).Count;
        if (layered == 0) letGo.Set();
        for (int i = 0; i < workers; i++)
        {
            int self = i;
            new Thread(() =>
            {
                Work(self);
                if (Interlocked.Decrement(ref working) == 0) LetGoHeld();
                if (Interlocked.Decrement(ref running) == 0) Milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds;
            }) { IsBackground = true, Name = "shader forms" }.Start();
        }
    }

    /// <summary>Each worker ends after the form it is at.</summary>
    internal void Stop() { stop = true; go.Set(); letGo.Set(); }

    /// <summary>All but <paramref name="count"/> workers end after the form they are at.</summary>
    internal void Keep(int count) => keep = count;

    /// <summary>Whether the workers may go on; else they wait after the form they are at.</summary>
    internal void Go(bool on)
    {
        if (on == go.IsSet) return;
        if (on) go.Set(); else go.Reset();
    }

    /// <summary>Lets the held shaders go, once no pipeline is being compiled: after the last form of a pass of its own (all of them
    /// held to the list's end were 0.3 GB), and the last worker what a stop left. The renderer frees a shader after
    /// the compiles of its pipelines and its frame waits for them, and nothing tells when those of a form another pass draws are
    /// done: let go at once, each held the window for up to a second. Also after <see cref="Stop"/>; the quit ends it.</summary>
    void LetGoHeld()
    {
        while (!held.IsEmpty)
        {
            if (!EngineCalls.Enter()) return;
            try
            {
                if (!PathTracer.PipelinesCompiling)
                    while (held.TryTake(out var shader)) shader.Dispose();
            }
            finally { EngineCalls.Leave(); }
            Thread.Sleep(20);
        }
    }

    void LayeredDone(int i)
    {
        if (work[i].Layer == 0 || Interlocked.Decrement(ref layered) != 0) return;
        LetGoHeld();
        letGo.Set();
    }

    void Work(int self)
    {
        while (true)
        {
            if (Volatile.Read(ref next) < work.Count - 1) go.Wait();   // with nothing left to take it ends, a field or not
            if (stop || self >= keep || Interlocked.Increment(ref next) is var i && i >= work.Count) return;
            if (work[i].Layer == 0) letGo.Wait();
            if (stop || !EngineCalls.Enter()) { LayeredDone(i); return; }
            long at = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                var shader = new Shader { Code = work[i].Code ?? ShaderFormList.Code(work[i].Form) };
                using var own = work[i].Layer == 0 ? shader : null;      // its compiles are over when Compile returns
                if (own == null) held.Add(shader);
                var pairs = new List<(Shader, ulong)>();
                foreach (var f in work[i].Formats) pairs.Add((shader, f));
                if (work[i].Layer == 0) ShaderStore.Compile(pairs);
                else
                {
                    // while the window is minimised nothing is drawn, so nothing is compiled: it is asked again until it is
                    ShaderStore.OnLayer(shader, work[i].Layer);
                    try { while (!ShaderStore.SeenOnLayer(pairs).Result) if (stop || EngineCalls.Closed) return; }
                    finally { ShaderStore.OffLayer(shader); }
                }
            }
            // a form that cannot be made counts as done: it would fail at every start
            catch (Exception e) { EngineCalls.Warn($"shader form {work[i].Name.Replace('\t', ' ')}: {e.Message}"); }
            finally
            {
                EngineCalls.Leave();
                LayeredDone(i);
            }
            Interlocked.Increment(ref done);
            if (times) EngineCalls.Print($"shader form {i} {System.Diagnostics.Stopwatch.GetElapsedTime(at).TotalMilliseconds:0.0} ms, {work[i].Formats.Length} formats: {work[i].Name.Replace('\t', ' ')}");
        }
    }
}
