using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Godot;

namespace Ms2Godot;

/// <summary>
/// The engine shaders of one kind, one per form (a key text), made by whoever asks first: the main thread's build of a
/// material or the worker that read the model it is for. Godot translates a shader when the first material takes it, on the
/// thread that sets it (13 to 27 ms a form, in every process: its disk cache holds only the driver's part), so a form first
/// met in play held that frame. A worker that has read a model asks for the forms its meshes draw in
/// (<see cref="ModelBuilder.ReadyShaders"/>, <see cref="Net.EffectInstance.ReadyShaders"/>) and
/// has them translated there (<see cref="Ready"/>).
/// </summary>
internal sealed class ShaderStore
{
    readonly ConcurrentDictionary<string, Lazy<Shader>> made = new(StringComparer.Ordinal);

    /// <summary>The shader of <paramref name="key"/>, made with <paramref name="make"/> once; any thread. A second thread asking
    /// meanwhile waits for the first one's.</summary>
    public Shader Of<T>(string key, T from, Func<T, Shader> make) => made.TryGetValue(key, out var kept) ? kept.Value : Make(key, from, make);

    // apart, so that a kept shader's lookup makes no closure
    Shader Make<T>(string key, T from, Func<T, Shader> make) => made.GetOrAdd(key, new Lazy<Shader>(() => make(from))).Value;

    static readonly ConcurrentDictionary<Shader, Lazy<bool>> ready = new();

    /// <summary>The shaders <see cref="Ready"/> had translated (checks).</summary>
    internal static int ReadyCount;

    /// <summary>Has the engine translate <paramref name="s"/> on the calling worker, unless it was already asked to, and asks
    /// its uniform names (<see cref="MaterialCopy"/>: a wait on the render thread). Between <see cref="EngineCalls.Enter"/> and
    /// <see cref="EngineCalls.Leave"/>. When it returns, a material takes the shader at no cost.</summary>
    public static void Ready(Shader s)
    {
        if (s == null || ready.TryGetValue(s, out var done) && done.IsValueCreated) return;
        _ = ready.GetOrAdd(s, static s => new Lazy<bool>(() =>
        {
            s.GetRid();
            MaterialCopy.UniformNames(s);
            Interlocked.Increment(ref ReadyCount);
            return true;
        })).Value;
    }

    /// <summary>Whether a worker has made <paramref name="s"/> ready.</summary>
    public static bool IsReady(Shader s) => s != null && ready.TryGetValue(s, out var done) && done.IsValueCreated;

    // the pairs of a shader and a vertex format asked for so far, each with the sign its asker gives when the pipelines are there
    static readonly ConcurrentDictionary<(Shader Shader, ulong Format), ManualResetEventSlim> draws = new();

    /// <summary>The pairs <see cref="Draws"/> had compiled (checks).</summary>
    internal static int DrawCount;

    /// <summary>Has the driver compile what the renderer needs to draw a surface of vertex format <c>Format</c>
    /// (<see cref="ModelBuilder.FormOf"/>) through <c>Shader</c>, on the engine's own threads, and returns when all of it is
    /// there; a pair asked for before costs nothing. The renderer compiles such a pipeline when a surface that needs it is first
    /// seen, and the draw of that frame waits for it: 100 to 600 ms a form with an empty driver cache. A mesh created together
    /// with its material is the engine's way to have that done by the thread that loads it (rendering_server_default.h,
    /// mesh_create_from_surfaces), so this makes one of three vertices for each pair and lets it go again. A worker calls it,
    /// after <see cref="Ready"/>, between <see cref="EngineCalls.Enter"/> and <see cref="EngineCalls.Leave"/>.</summary>
    public static void Draws(List<(Shader Shader, ulong Format)> pairs)
    {
        FirstsBegin();
        try { DrawsOf(pairs); }
        finally { FirstsEnd(); }
    }

    /// <summary>A worker reads models something waits for, and will ask <see cref="Draws"/> for them: what waits in
    /// <see cref="Later"/> stays there until <see cref="FirstsEnd"/>.</summary>
    public static void FirstsBegin() => Interlocked.Increment(ref firsts);

    public static void FirstsEnd()
    {
        Volatile.Write(ref firstsDone, System.Diagnostics.Stopwatch.GetTimestamp());
        Interlocked.Decrement(ref firsts);
    }

    static void DrawsOf(List<(Shader Shader, ulong Format)> pairs)
    {
        List<(Shader Shader, ulong Format)> mine = null;
        List<ManualResetEventSlim> others = null;
        foreach (var pair in pairs)
        {
            if (pair.Shader == null) continue;
            if (!draws.TryGetValue(pair, out var sign) && draws.TryAdd(pair, new ManualResetEventSlim())) (mine ??= new()).Add(pair);
            else if ((sign ?? draws[pair]) is { IsSet: false } underWay) (others ??= new()).Add(underWay);
        }
        if (mine != null)
        {
            try { Compile(mine); }
            finally { foreach (var pair in mine) draws[pair].Set(); }
            Interlocked.Add(ref DrawCount, mine.Count);
        }
        if (others != null)
            foreach (var sign in others) sign.Wait();
    }

    // what may draw later (the forms of a fade), by who asks: compiled only while nobody waits for what draws first
    static readonly ConcurrentQueue<Func<List<(Shader Shader, ulong Format)>>> later = new();
    static int firsts, laterRuns;
    static long firstsDone;   // when the last of them ended (Stopwatch)
    const int LaterAtOnce = 4, LaterLookMs = 20;
    // so long nobody waited: the main thread has dressed who did, with the driver to itself
    const double LaterQuietMs = 1000;
    // where players keep coming there is no such moment: a few of them all the same, before their fades draw
    internal const double LaterMostMs = 5000;

    /// <summary>Has the pairs of <paramref name="ask"/> (a worker calls it) compiled once no <see cref="Draws"/> has been
    /// under way for a moment, a few at a time where that takes too long. The driver takes them in the order they come: put
    /// behind each model at once, the fades of the first players of a crowd were compiled before what the next ones wait for.</summary>
    public static void Later(Func<List<(Shader Shader, ulong Format)>> ask)
    {
        later.Enqueue(ask);
        if (Interlocked.CompareExchange(ref laterRuns, 1, 0) == 0) System.Threading.Tasks.Task.Run(RunLater);
    }

    static async System.Threading.Tasks.Task RunLater()
    {
        static double Since(long at) => System.Diagnostics.Stopwatch.GetElapsedTime(at).TotalMilliseconds;
        long last = System.Diagnostics.Stopwatch.GetTimestamp();   // the last look that took some
        do
        {
            try
            {
                while (!later.IsEmpty && !EngineCalls.Closed)
                {
                    bool waited = Volatile.Read(ref firsts) > 0 || Since(Volatile.Read(ref firstsDone)) < LaterQuietMs;
                    if (waited && Since(last) < LaterMostMs)
                    {
                        await System.Threading.Tasks.Task.Delay(LaterLookMs).ConfigureAwait(false);
                        continue;
                    }
                    last = System.Diagnostics.Stopwatch.GetTimestamp();
                    var pairs = new List<(Shader Shader, ulong Format)>();
                    for (int i = 0; i < LaterAtOnce && later.TryDequeue(out var ask); i++) if (ask() is { } more) pairs.AddRange(more);
                    if (pairs.Count == 0 || !EngineCalls.Enter()) continue;
                    try { DrawsOf(pairs); }
                    finally { EngineCalls.Leave(); }
                }
            }
            catch (Exception e) { EngineCalls.WarnOnce("later shaders", $"shaders compiled ahead: {e.Message}"); }
            finally { Volatile.Write(ref laterRuns, 0); }
        }
        // one asked for after the last look, before the flag was down
        while (!later.IsEmpty && !EngineCalls.Closed && Interlocked.CompareExchange(ref laterRuns, 1, 0) == 0);
    }

    static void Compile(List<(Shader Shader, ulong Format)> pairs)
    {
        var surfaces = new Godot.Collections.Array<Godot.Collections.Dictionary>();   // perf-ok: on a worker, once per batch of new shaders, disposed below
        var materials = new ShaderMaterial[pairs.Count];
        for (int i = 0; i < pairs.Count; i++)
        {
            // the shader set before the engine's material is asked for: the material is then made whole on this thread
            materials[i] = new ShaderMaterial { Shader = pairs[i].Shader };
            surfaces.Add(StandIn(pairs[i].Format, materials[i].GetRid()));
        }
        var mesh = RenderingServer.MeshCreateFromSurfaces(surfaces);
        RenderingServer.FreeRid(mesh);
        foreach (var m in materials) m.Dispose();
        foreach (var d in surfaces) d.Dispose();
        ((Godot.Collections.Array)surfaces).Dispose();
    }

    const int Corners = 3;

    // one triangle without extent in the given format
    static Godot.Collections.Dictionary StandIn(ulong format, Rid material)
    {
        bool Has(Mesh.ArrayFormat f) => (format & (ulong)f) != 0;
        int vertex = 12 + (Has(Mesh.ArrayFormat.FormatNormal) ? 4 : 0) + (Has(Mesh.ArrayFormat.FormatTangent) ? 4 : 0);
        int attribute = (Has(Mesh.ArrayFormat.FormatColor) ? 4 : 0) + (Has(Mesh.ArrayFormat.FormatTexUV) ? 8 : 0) + (Has(Mesh.ArrayFormat.FormatTexUV2) ? 8 : 0);
        for (int c = 0; c < 4; c++)   // the custom arrays of a character or effect mesh are offsets: three floats
            if (Has((Mesh.ArrayFormat)((ulong)Mesh.ArrayFormat.FormatCustom0 << c))) attribute += 12;
        var d = new Godot.Collections.Dictionary
        {
            ["primitive"] = (int)Mesh.PrimitiveType.Triangles, ["format"] = format, ["vertex_count"] = Corners, ["vertex_data"] = new byte[vertex * Corners],
            ["index_count"] = 3, ["index_data"] = new byte[3 * sizeof(ushort)], ["aabb"] = new Aabb(), ["material"] = material,
        };
        if (attribute > 0) d["attribute_data"] = new byte[attribute * Corners];
        if (Has(Mesh.ArrayFormat.FormatBones)) d["skin_data"] = new byte[16 * Corners];
        return d;
    }
}
