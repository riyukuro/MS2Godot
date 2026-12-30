using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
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
    Shader Make<T>(string key, T from, Func<T, Shader> make)
    {
        if (StallRecorder.Enabled) StallRecorder.Note("shader " + key);
        return made.GetOrAdd(key, new Lazy<Shader>(() =>
        {
#if MS2_TESTHOOKS
            if (EngineCalls.OnMainThread) lock (MainMade) MainMade.Add(key);
#endif
            return ShaderStandIn.Named(make(from), key);
        })).Value;
    }

#if MS2_TESTHOOKS
    /// <summary>The forms the main thread put together itself (checks).</summary>
    internal static readonly List<string> MainMade = new();
#endif

    static readonly ConcurrentDictionary<Shader, Lazy<bool>> ready = new();

    /// <summary>The shaders <see cref="Ready"/> had translated (checks).</summary>
    internal static int ReadyCount;

    /// <summary>Has the engine translate <paramref name="s"/> on the calling worker, unless it was already asked to, and builds
    /// the list of its uniform names (<see cref="MaterialCopy"/>). Between <see cref="EngineCalls.Enter"/> and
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
            try
            {
                var layered = mine.FindAll(static p => layers.ContainsKey(p.Shader));
                int needed = layered.Count;
                lock (early)
                    layered.RemoveAll(static p =>
                    {
                        if ((LayerOf(p.Shader) & undrawn) == 0) return false;
                        early.Add(p);
                        return true;
                    });
                // first, as nothing tells when they are there: they have the time the others take
                Task seen = layered.Count == 0 ? null : SeenOnLayer(layered);
                if (needed < mine.Count) Compile(needed == 0 ? mine : mine.FindAll(static p => !layers.ContainsKey(p.Shader)));
                seen?.Wait(SeenWaitMs);
            }
            finally { foreach (var pair in mine) draws[pair].Set(); }
            Interlocked.Add(ref DrawCount, mine.Count);
        }
        if (others != null)
            foreach (var sign in others) sign.Wait();
    }

    /// <summary>Whether <see cref="Draws"/> had <paramref name="s"/> compiled for <paramref name="format"/> (the checks).</summary>
    internal static bool Drawable(Shader s, ulong format) => draws.TryGetValue((s, format), out var sign) && sign.IsSet;

    // the visual layer of the shaders one pass alone draws (the glow and the shimmer pass)
    static readonly ConcurrentDictionary<Shader, uint> layers = new();

    /// <summary>Tells <see cref="Draws"/> that <paramref name="s"/> draws on <paramref name="layer"/> alone, in a view with a
    /// float target. A mesh's own pipelines are made for what the first layer's views draw into, the world's 8 bits; a pipeline
    /// for another target is made only once an instance on that view's layer exists, then on the first draw's time.</summary>
    internal static Shader OnLayer(Shader s, uint layer)
    {
        layers[s] = layer;
        return s;
    }

    // the glow layer until its view has been drawn, and what was asked for before: the engine makes a pipeline for a layer's own
    // target only from the first frame that view is drawn in on, and a pair is asked for once
    static uint undrawn = GlowPass.Bit;
    static readonly List<(Shader Shader, ulong Format)> early = new();

    /// <summary>A view that draws <paramref name="layer"/> alone is in the tree: once it was drawn, what was asked for on that layer
    /// before (by the character list, by a load's first frame) is made, and what is asked for later is made at once. Main thread.</summary>
    internal static async void ViewMade(SubViewport view, uint layer)
    {
        if ((undrawn & layer) == 0) return;
        for (int i = 0; i < 2; i++) await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (!GodotObject.IsInstanceValid(view) || view.RenderTargetUpdateMode == SubViewport.UpdateMode.Disabled) return;   // switched off before it was drawn
        List<(Shader Shader, ulong Format)> now;
        lock (early)
        {
            undrawn &= ~layer;
            now = early.FindAll(p => (LayerOf(p.Shader) & layer) != 0);
            early.RemoveAll(p => (LayerOf(p.Shader) & layer) != 0 || LayerOf(p.Shader) == 0);
        }
        if (now.Count == 0) return;
        _ = Task.Run(() =>
        {
            if (!EngineCalls.Enter()) return;
            try { SeenOnLayer(now); }
            finally { EngineCalls.Leave(); }
        });
    }

    /// <summary>Forgets a shader that is about to be let go.</summary>
    internal static void OffLayer(Shader s) => layers.TryRemove(s, out _);

    /// <summary>The layer of <see cref="OnLayer"/>, 0 for a shader of the world.</summary>
    internal static uint LayerOf(Shader s) => layers.GetValueOrDefault(s);

    const int SeenWaitMs = 150, SeenFrames = 2, SeenCapMs = 60000;

    /// <summary>Has the pipelines of shaders on their own layer (<see cref="OnLayer"/>) made: an instance of a stand-in mesh is
    /// there on that layer for the renderer's next frames, seen by no camera, and the engine's threads compile what it needs.
    /// The task ends when the renderer has taken it (the compiles are under way then) and the instances are gone again; its
    /// result is false when no frame was drawn in all that time (a minimised window) or the game quits: nothing was compiled.</summary>
    internal static Task<bool> SeenOnLayer(List<(Shader Shader, ulong Format)> pairs)
    {
        var rids = new List<Rid>(pairs.Count * 2);
        var materials = new ShaderMaterial[pairs.Count];
        int from = Engine.GetFramesDrawn();
        for (int i = 0; i < pairs.Count; i++)
        {
            materials[i] = new ShaderMaterial { Shader = pairs[i].Shader };
            var surfaces = new Godot.Collections.Array<Godot.Collections.Dictionary> { StandIn(pairs[i].Format, default) };   // perf-ok: on a worker, once per new shader, disposed below
            var mesh = RenderingServer.MeshCreateFromSurfaces(surfaces);
            var instance = RenderingServer.InstanceCreate();
            RenderingServer.InstanceSetLayerMask(instance, LayerOf(pairs[i].Shader));
            RenderingServer.InstanceGeometrySetCastShadowsSetting(instance, RenderingServer.ShadowCastingSetting.Off);
            RenderingServer.InstanceGeometrySetMaterialOverride(instance, materials[i].GetRid());
            RenderingServer.InstanceSetBase(instance, mesh);
            rids.Add(instance);
            rids.Add(mesh);
            foreach (var d in surfaces) d.Dispose();
            ((Godot.Collections.Array)surfaces).Dispose();
        }
        if (EngineCalls.Enter()) return Task.Run(() => LetGoOnceSeen(rids, materials, from));
        LetGo(rids, materials);
        return Task.FromResult(false);
    }

    static async Task<bool> LetGoOnceSeen(List<Rid> rids, ShaderMaterial[] materials, int from)
    {
        // engine work until they are gone: the quit waits for it, and an instance left to the renderer's own end has lost its material
        // by then (errors, and now and then a double free that kept the process)
        try
        {
            // a window that is not drawn (minimised) takes none
            for (int ms = 0; ; ms += 4)
            {
                bool seen = Engine.GetFramesDrawn() - from > SeenFrames;
                if (seen || ms >= SeenCapMs || EngineCalls.Closed)
                {
                    LetGo(rids, materials);
                    return seen;
                }
                await Task.Delay(4);
            }
        }
        finally { EngineCalls.Leave(); }
    }

    static void LetGo(List<Rid> rids, ShaderMaterial[] materials)
    {
        foreach (var rid in rids) RenderingServer.FreeRid(rid);
        foreach (var m in materials) m.Dispose();
    }

    /// <summary><see cref="Draws"/> for pairs nobody else asks for, kept nowhere.</summary>
    internal static void Compile(List<(Shader Shader, ulong Format)> pairs)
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

    // a vertex's bytes in a custom array of each Mesh.ArrayCustomFormat
    static readonly int[] CustomBytes = { 4, 4, 4, 8, 4, 8, 12, 16 };

    // one triangle without extent in the given format
    static Godot.Collections.Dictionary StandIn(ulong format, Rid material)
    {
        bool Has(Mesh.ArrayFormat f) => (format & (ulong)f) != 0;
        int vertex = 12 + (Has(Mesh.ArrayFormat.FormatNormal) ? 4 : 0) + (Has(Mesh.ArrayFormat.FormatTangent) ? 4 : 0);
        int attribute = (Has(Mesh.ArrayFormat.FormatColor) ? 4 : 0) + (Has(Mesh.ArrayFormat.FormatTexUV) ? 8 : 0) + (Has(Mesh.ArrayFormat.FormatTexUV2) ? 8 : 0);
        for (int c = 0; c < 4; c++)
            if (Has((Mesh.ArrayFormat)((ulong)Mesh.ArrayFormat.FormatCustom0 << c)))
                attribute += CustomBytes[(int)(format >> ((int)Mesh.ArrayFormat.FormatCustom0Shift + c * (int)Mesh.ArrayFormat.FormatCustomBits)) & (int)Mesh.ArrayFormat.FormatCustomMask];
        var d = new Godot.Collections.Dictionary
        {
            ["primitive"] = (int)Mesh.PrimitiveType.Triangles, ["format"] = format, ["vertex_count"] = Corners, ["vertex_data"] = new byte[vertex * Corners],
            ["index_count"] = 3, ["index_data"] = new byte[3 * sizeof(ushort)], ["aabb"] = new Aabb(),
        };
        if (material.IsValid) d["material"] = material;
        if (attribute > 0) d["attribute_data"] = new byte[attribute * Corners];
        if (Has(Mesh.ArrayFormat.FormatBones)) d["skin_data"] = new byte[16 * Corners];
        return d;
    }
}
