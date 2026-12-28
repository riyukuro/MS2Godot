using System;
using System.Collections.Generic;
using System.Threading;
using Godot;

namespace Ms2Godot;

/// <summary>
/// Compiles every shader form of the list (<see cref="ShaderFormList"/>) and the strips' and bars' own shaders for the vertex
/// formats they are drawn from, on workers, so the engine's shader cache and the driver's hold them before anything of play
/// asks (setup's <see cref="PipelineWarmup"/>). The most used forms go first. It keeps no shader: in play a form is translated
/// again by whoever loads its model (<see cref="ShaderStore.Ready"/>), and finds the compiled ones in the caches.
/// The renderer's pipelines depend on what it has drawn so far (its shadow and depth passes), so it runs after a field was drawn.
/// </summary>
internal sealed class ShaderFormWarm
{
    readonly List<(string Name, string Code, ulong[] Formats)> work = new();
    int next = -1, done, running;
    volatile bool stop;
    readonly int workers = Math.Clamp(System.Environment.ProcessorCount - 1, 2, 16);
    readonly bool times;

    /// <summary>The shaders to compile, and how many are.</summary>
    internal int Total => work.Count;
    internal int Done => Volatile.Read(ref done);
    /// <summary>All workers have ended.</summary>
    internal bool Finished => Volatile.Read(ref running) == 0;
    /// <summary>The time from the start to the last worker's end.</summary>
    internal double Milliseconds { get; private set; }

    /// <summary>The shaders not in the list, made by a class of their own from one text and drawn from its own meshes.</summary>
    static IEnumerable<(string Name, string Code, ulong[] Formats)> Own()
    {
        const Mesh.ArrayFormat strip = Mesh.ArrayFormat.FormatVertex | Mesh.ArrayFormat.FormatTexUV;
        // the swoosh's mesh is built without an index array, the ribbon's, beam's and lightning's with one
        ulong[] strips = { Version | (ulong)strip, Version | (ulong)(strip | Mesh.ArrayFormat.FormatIndex) };
        foreach (var (name, code) in Net.SwooshEffect.ShaderForms()) yield return (name, code, strips);
        ulong[] primitive = { Net.EffectInstance.QuadFormat };
        foreach (var (name, code) in World.AoeTelegraphProjector.ShaderForms()) yield return (name, code, primitive);
        foreach (var (name, code) in Net.CombatLayer.ShaderForms()) yield return (name, code, primitive);
    }

    const ulong Version = (ulong)RenderingServer.ArrayFormat.FlagFormatCurrentVersion;

    internal ShaderFormWarm()
    {
        foreach (var own in Own()) work.Add(own);
        foreach (var form in ShaderFormList.Load())
        {
            var code = ShaderFormList.Code(form);
            if (code != null) work.Add((form.Key, code, form.Formats));
        }
        if (TestHooks.Env(Hook.SHADER_FORMS)?.Split(',') is { Length: 2 } asked)
        {
            workers = asked[0].ToInt();
            if (asked[1].ToInt() < work.Count) work.RemoveRange(asked[1].ToInt(), work.Count - asked[1].ToInt());
            times = true;
        }
    }

    /// <summary>Starts the workers. The engine compiles on threads of its own; a worker translates a form and waits for it.</summary>
    internal void Start()
    {
        long since = System.Diagnostics.Stopwatch.GetTimestamp();
        running = workers;
        for (int i = 0; i < workers; i++)
            new Thread(() =>
            {
                try { Work(); }
                catch (Exception e) { EngineCalls.Warn("shader forms: " + e.Message); }
                if (Interlocked.Decrement(ref running) == 0) Milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds;
            }) { IsBackground = true, Name = "shader forms" }.Start();
    }

    /// <summary>Each worker ends after the form it is at.</summary>
    internal void Stop() => stop = true;

    void Work()
    {
        while (!stop && Interlocked.Increment(ref next) is var i && i < work.Count)
        {
            if (!EngineCalls.Enter()) return;
            long at = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                using var shader = new Shader { Code = work[i].Code };
                var pairs = new List<(Shader, ulong)>();
                foreach (var f in work[i].Formats) pairs.Add((shader, f));
                ShaderStore.Compile(pairs);
            }
            finally { EngineCalls.Leave(); }
            Interlocked.Increment(ref done);
            if (times) GD.Print($"shader form {i} {System.Diagnostics.Stopwatch.GetElapsedTime(at).TotalMilliseconds:0.0} ms, {work[i].Formats.Length} formats: {work[i].Name.Replace('\t', ' ')}");
        }
    }
}
