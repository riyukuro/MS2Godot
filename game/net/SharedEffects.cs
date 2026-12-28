using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2Godot.World;

namespace Ms2Godot.Net;

/// <summary>
/// The effects that lie at many places at once, the rarity glows of the items on the ground: an effect that is one looped nif
/// runs a few times (<see cref="EffectInstance.Leader"/>) and every place draws one of those with instances of its own, so 300
/// items step as many effects as a handful. An effect starts at time 0 when its item comes to rest, so items that come to rest
/// together share a leader and a later one gets a new one, up to <see cref="Most"/> of an effect; past that a place takes the
/// leader whose time in the loop is nearest to a fresh one's. Everything else goes to the field's service as it is: a one-shot,
/// an effect of several parts, one a leader cannot draw (<see cref="EffectInstance.Shareable"/>), and all of them under the ray
/// tracer, which traces the mesh as it is stored and not where the shader puts it.
/// </summary>
public sealed partial class SharedEffects : Node3D, IRegionSkillEffects
{
    /// <summary>The leaders of one effect at most.</summary>
    internal const int Most = 4;
    /// <summary>How far a leader's time may be from a new effect's (0) for a place to share it while more can be made, in seconds.</summary>
    internal const float Together = 0.1f;
    /// <summary>Two draws of an effect with the same key (a pillar in two layers) go in the file's order, the later one on top: the
    /// client's sort leaves equal depths as they fall (NiBackToFrontAccumulator::SortObjectsByDepth), and so does the engine's.</summary>
    internal const float TieStep = 0.002f;
    /// <summary>Every place looks for its ground again within this time, a few a frame (the client casts for each every frame).</summary>
    const float GroundSeconds = 0.5f;

    sealed class Leader
    {
        public string Effect; public EffectInstance Fx; public float Time, Period;
        public readonly List<Place> Places = new();
        public bool[] On; public Transform3D[] At; public Vector3[] C; public float[] R;
    }

    sealed class Place
    {
        public int Handle; public Leader Leader; public Rid[] Draws; public Transform3D Unsnapped, Spot, FileSpace, World; public bool OnGround, Hidden;
    }

    readonly RegionSkills service;
    readonly Dictionary<int, Place> places = new();
    readonly List<Place> order = new();              // the same, for the ground's turns
    readonly Dictionary<string, List<Leader>> leaders = new();
    int next = -1, turn;
    internal int Seed = 7000;
    float turns;
    Vector3 eye;   // the camera the turning draws' bounds were last turned to

    /// <summary>Draw calls to the engine for the places, by kind (checks and measurements).</summary>
    internal static long ShowWrites, BoundWrites, MoveWrites;
    internal IEnumerable<EffectInstance> Running { get { foreach (var all in leaders.Values) foreach (var l in all) yield return l.Fx; } }
    internal int PlaceCount => places.Count;
    internal int LeaderCount { get { int n = 0; foreach (var l in leaders.Values) n += l.Count; return n; } }

    internal SharedEffects(RegionSkills service)
    {
        this.service = service;
        Name = "SharedEffects";
        ProcessPriority = EffectInstance.OnGroundPriority;
    }

    public bool Has(string effect) => service.Has(effect);
    public void Insert(string effect, Xform at, bool always, int randomIndex) => service.Insert(effect, at, always, randomIndex);
    public bool ShouldSkipByView(string effect, int kind, Vec3 at) => ((IRegionSkillEffects)service).ShouldSkipByView(effect, kind, at);
    public int ObjectKind(int objectId) => ((IRegionSkillEffects)service).ObjectKind(objectId);
    public bool IsHostileOwner(int objectId) => ((IRegionSkillEffects)service).IsHostileOwner(objectId);
    public bool OptimalHidden(int objectId) => ((IRegionSkillEffects)service).OptimalHidden(objectId);

    public int Spawn(string effect, Xform at, bool always, int randomIndex)
    {
        if (!IsInsideTree() || PathTracer.EngineOn || service.OneLoop(effect) is not var (part, scene, local) || scene == null) return service.Spawn(effect, at, always, randomIndex);
        if (places.Count == 0) See();
        var world = at.Compose(local);
        var file = EffectInstance.ZUp(ModelBuilder.ToGodot(world));
        var place = new Place { Handle = next--, FileSpace = file, Unsnapped = Transform3D.Identity, Spot = Transform3D.Identity, OnGround = part.OnGround };
        if (part.OnGround) place.Spot = EffectGround.OnGround(place.Unsnapped, this, file.Origin);
        var leader = place.Leader = LeaderFor(effect, part, scene, place.Spot, file);
        leader.Places.Add(place);
        var draws = leader.Fx.SharedDraws;
        place.Draws = new Rid[draws.Length];
        var scenario = GetWorld3D().Scenario;
        place.World = GlobalTransform * place.Spot * file;
        for (int i = 0; i < draws.Length; i++)
        {
            var d = draws[i];
            var rid = place.Draws[i] = RenderingServer.InstanceCreate2(d.Base, scenario);
            RenderingServer.InstanceGeometrySetMaterialOverride(rid, d.Material);
            RenderingServer.InstanceGeometrySetCastShadowsSetting(rid, RenderingServer.ShadowCastingSetting.Off);
            RenderingServer.InstanceSetLayerMask(rid, d.Layers);
            if (d.Box is { } box) RenderingServer.InstanceSetCustomAabb(rid, box);
            RenderingServer.InstanceSetTransform(rid, place.World * leader.At[i]);
            if (!leader.On[i]) RenderingServer.InstanceSetVisible(rid, false);
            if (d.Keyed) { RenderingServer.InstanceSetPivotData(rid, i * TieStep, true); Bound(place, i, d); }
        }
        places[place.Handle] = place;
        order.Add(place);
        return place.Handle;
    }

    Leader LeaderFor(string effect, EffectPart part, EffectScene scene, in Transform3D spot, in Transform3D file)
    {
        if (!leaders.TryGetValue(effect, out var all)) leaders[effect] = all = new();
        Leader best = null, free = null;
        float off = float.MaxValue;
        foreach (var l in all)
        {
            if (l.Places.Count == 0) { free ??= l; continue; }
            float o = Math.Min(l.Time, l.Period - l.Time);
            if (o < off) { off = o; best = l; }
        }
        if (best != null && off <= Together) return best;
        if (free != null) { Put(free.Fx, spot, file); free.Fx.Restart(0); free.Time = 0; Take(free, all: true); return free; }
        if (all.Count >= Most) return best;
        var fx = EffectInstance.Leader(scene, service.Builder, Seed++, part.UseLighting);
        fx.Name = "SharedEffect";
        fx.ProcessMode = ProcessModeEnum.Disabled;   // stepped here, before the places take its draws
        Put(fx, spot, file);
        AddChild(fx);
        int n = fx.SharedDraws.Length;
        var made = new Leader { Effect = effect, Fx = fx, Period = (float)Math.Max(scene.Duration, 1.0 / 30), On = new bool[n], At = new Transform3D[n], C = new Vector3[n], R = new float[n] };
        Take(made, all: true);
        all.Add(made);
        return made;
    }

    /// <summary>
    /// Behind the loading screen: the first leader of an effect, which the first place then takes, and the forms its draws have
    /// asked of the engine, so that an item that comes to rest makes no shader. Nothing for an effect the service plays itself.
    /// </summary>
    internal System.Threading.Tasks.Task Ready(IEnumerable<string> effects)
    {
        if (!IsInsideTree() || PathTracer.EngineOn) return System.Threading.Tasks.Task.CompletedTask;
        var forms = new List<(Shader, ulong)>();
        foreach (var effect in effects)
        {
            if (string.IsNullOrEmpty(effect) || leaders.ContainsKey(effect) || service.OneLoop(effect) is not var (part, scene, local)) continue;
            LeaderFor(effect, part, scene, Transform3D.Identity, EffectInstance.ZUp(ModelBuilder.ToGodot(local)));
            forms.AddRange(Forms(leaders[effect][0].Fx));
        }
        // the compiles on a worker, all at once; the loading screen stays while the engine compiles
        return forms.Count == 0 ? System.Threading.Tasks.Task.CompletedTask : System.Threading.Tasks.Task.Run(() => ModelBuilder.ReadyDraws(forms));
    }

    internal static List<(Shader Shader, ulong Format)> Forms(EffectInstance leader)
    {
        var forms = new List<(Shader, ulong)>();
        foreach (var d in leader.SharedDraws) if (!forms.Contains((d.Shader, d.Format))) forms.Add((d.Shader, d.Format));
        return forms;
    }

    static void Put(EffectInstance fx, in Transform3D spot, in Transform3D file)
    {
        fx.SetZ(file);
        fx.Transform = spot;
    }

    /// <summary>The leader's draws as they are after a step, told to its places where they changed.</summary>
    void Take(Leader l, bool all = false)
    {
        var draws = l.Fx.SharedDraws;
        for (int i = 0; i < draws.Length; i++)
        {
            var d = draws[i];
            bool shown = d.On && !l.On[i];
            if (d.On != l.On[i])
            {
                l.On[i] = d.On;
                foreach (var p in l.Places) if (!p.Hidden) { RenderingServer.InstanceSetVisible(p.Draws[i], d.On); ShowWrites++; }
            }
            if (d.At != l.At[i])
            {
                l.At[i] = d.At;
                foreach (var p in l.Places) { RenderingServer.InstanceSetTransform(p.Draws[i], p.World * d.At); MoveWrites++; }
            }
            if (!d.Keyed || !d.On && !all) continue;
            if (!all && d.C == l.C[i] && d.R == l.R[i] && !(d.Turns && (moved || shown))) continue;
            l.C[i] = d.C; l.R[i] = d.R;
            foreach (var p in l.Places) Bound(p, i, d);
        }
    }

    bool moved;   // the camera, in this step

    /// <summary>The bound a place's draw sorts by; one that turns to the camera has its centre turned as the shader turns it.</summary>
    void Bound(Place p, int i, EffectInstance.SharedDraw d)
    {
        if (!NativeSort.On) return;
        NativeSort.Sphere(p.Draws[i], Turned(p, i, d), p.Leader.R[i]);
        BoundWrites++;
    }

    Vector3 Turned(Place p, int i, EffectInstance.SharedDraw d)
    {
        var c = p.Leader.C[i];
        if (d.Turns)
        {
            var at = p.World * p.Leader.At[i];
            var to = (eye - at.Origin) * at.Basis;
            float len = MathF.Sqrt(to.X * to.X + to.Z * to.Z);
            if (len > 1e-12f) { float x = to.X / len, z = to.Z / len; c = new Vector3(z * c.X + x * c.Z, c.Y, z * c.Z - x * c.X); }
        }
        return c;
    }

    void See()
    {
        var at = EffectInstance.FrameCamera(GetViewport())?.GlobalPosition ?? eye;
        moved = at != eye;
        eye = at;
    }

    public override void _Process(double delta)
    {
        if (places.Count == 0) return;
        See();
        foreach (var all in leaders.Values)
            foreach (var l in all)
            {
                if (l.Places.Count == 0) continue;
                l.Time = (l.Time + (float)delta) % l.Period;
                l.Fx.StepBy((float)delta);
                Take(l);
            }
        turns += order.Count * (float)delta / GroundSeconds;
        for (int n = Math.Min((int)turns, order.Count); n > 0; n--)
        {
            turns--;
            var p = order[turn = (turn + 1) % order.Count];
            if (!p.OnGround) continue;
            var spot = EffectGround.OnGround(p.Unsnapped, this, p.FileSpace.Origin);
            if (spot == p.Spot) continue;
            p.Spot = spot;
            p.World = GlobalTransform * spot * p.FileSpace;
            for (int i = 0; i < p.Draws.Length; i++) { RenderingServer.InstanceSetTransform(p.Draws[i], p.World * p.Leader.At[i]); MoveWrites++; }
        }
    }

#if MS2_TESTHOOKS
    /// <summary>The bounds a place's keyed draws sort by, in world space (checks).</summary>
    internal List<(Vector3 C, float R)> KeyedAt(int handle)
    {
        var found = new List<(Vector3, float)>();
        var p = places[handle];
        for (int i = 0; i < p.Draws.Length; i++)
        {
            if (!p.Leader.Fx.SharedDraws[i].Keyed || !p.Leader.On[i]) continue;
            var w = p.World * p.Leader.At[i];
            found.Add((w * Turned(p, i, p.Leader.Fx.SharedDraws[i]), p.Leader.R[i] * w.Basis.Column0.Length()));
        }
        return found;
    }
#endif

    /// <summary>Stops the effect at the handle. The seconds are the service's: an item's effect ends at once.</summary>
    public void FadeOut(int handle, float seconds)
    {
        if (!places.Remove(handle, out var p)) { service.FadeOut(handle, seconds); return; }
        foreach (var rid in p.Draws) RenderingServer.FreeRid(rid);
        p.Leader.Places.Remove(p);
        int at = order.IndexOf(p);
        order[at] = order[^1];
        order.RemoveAt(order.Count - 1);
    }

    public void SetVisible(int handle, bool visible)
    {
        if (!places.TryGetValue(handle, out var p)) { ((IRegionSkillEffects)service).SetVisible(handle, visible); return; }
        if (p.Hidden == !visible) return;
        p.Hidden = !visible;
        for (int i = 0; i < p.Draws.Length; i++) RenderingServer.InstanceSetVisible(p.Draws[i], visible && p.Leader.On[i]);
    }

    public override void _ExitTree()
    {
        foreach (var p in order) foreach (var rid in p.Draws) RenderingServer.FreeRid(rid);
        foreach (var all in leaders.Values) foreach (var l in all) l.Places.Clear();
        places.Clear(); order.Clear();
    }
}
