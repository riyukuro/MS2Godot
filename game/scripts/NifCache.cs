using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;

namespace Ms2Godot;

/// <summary>
/// The process's cache of loaded models and textures: the client's CNifLoadingService, one per process
/// (nifeffectparam.cpp:1614). It is not cleared at a field change, only at shutdown (OnShutdown ClearTextureCache /
/// ClearNifCache, @0x141555e90) and by the user's ClearCaches command. Every frame (OnTick @0x141555e60) runs Sweep
/// (@0x1415543e0, nifeffectparam.cpp:1869), which acts once a minute (m_kSweepTimer.Check(60000), :1874) and removes an
/// entry that only the cache holds (refcount 1) and that has expired by its class: class 0 (NotCache) always, classes 3,
/// 4 and 5 (OtherSkill, NPC, DependTime) once unused for the lifetime (m_dLastUse + m_dLifetime &lt; now, m_dLifetime
/// 120 s), classes 1 and 2 (ForceKeep, MySkill) never. A texture that something else holds counts as used at each
/// sweep (nRefs &gt; 1: m_dLastUse = now, :1964); a model does not. A load of a cached entry sets its last use to the
/// game time and lowers its class to the asked one when that is lower (:2308-2310). Main thread.
/// <para>
/// A texture is held while a material or another node refers to it (its Godot reference count past the cache's own).
/// A model's data is managed, so a field that uses one holds it with a <see cref="Lease"/> until the field is freed.
/// </para>
/// STILL-OPEN: the field entities' own NIFs go through Gamebryo's SceneGraphService asset cache in the client
/// (MS2SceneGraphService::RemoveUnusedCacheAssetData @0x1414f1760, ms2scenegraphservice.cpp:384; the entity's asset is
/// dropped once no entity uses it), whose timing is in the SDK, not in src. They are kept here by the
/// CNifLoadingService rule at class 5 (DependTime), the class of the field's palette textures (MS2DefaultTexturePalette,
/// ms2scenegraphservice.cpp:177/184 -> FindTexture @0x141553eb0 / AddTexture @0x1415540f0). The render-device-lost skip
/// (DAT_143ae1f20) has no counterpart here.
/// <para>
/// A field load also sweeps (<see cref="FieldLoaded"/>): the client's SceneGraphService drops a field entity's asset once no
/// entity uses it (MS2SceneGraphService::RemoveSceneGraph @0x1414f3340 -> RemoveEntityFromAssetData,
/// ms2scenegraphservice.cpp), so the props of a field left behind do not wait out the lifetime here either. An entry of
/// classes 3 to 5 that no field holds and that was not used since the previous field load (the field before this one,
/// and anything used while standing in it) goes at once; the previous field's stay, so a hop back to it loads from the
/// cache.
/// </para>
/// </summary>
public static class NifCache
{
    /// <summary>The client's cache classes (m_nClass).</summary>
    public enum CacheClass { NotCache = 0, ForceKeep = 1, MySkill = 2, OtherSkill = 3, Npc = 4, DependTime = 5 }

    /// <summary>m_dLifetime (nifeffectparam.cpp:1614).</summary>
    public const double LifetimeSec = 120;
    /// <summary>m_kSweepTimer.Check(60000) (nifeffectparam.cpp:1874).</summary>
    public const double SweepIntervalSec = 60;

    /// <summary>Data kept beside the models that something may still draw (a flipbook's texture array): held as a texture is,
    /// by the references to it.</summary>
    internal interface IDrawn { bool Drawn { get; } }

    internal sealed class Entry
    {
        public object Data;
        public CacheClass Class;
        public double LastUse;
        public int Leases;          // models: the fields that use it
        public int Field;           // the field load count at its last use (FieldLoaded)
        public string[] Textures;   // models: the keys of the textures it loads later (KeepTextures)
        public bool Held;           // textures: a model in use names it (HoldTextures), for one pass
    }

    static readonly Dictionary<(PackSet, string), Entry> models = new();
    static readonly Dictionary<(PackSet, string), Entry> textures = new();
    static readonly List<(PackSet, string)> dropped = new();
    static double lastSweep = double.NaN;
    static int fieldLoads;
    static bool ticking;

    /// <summary>
    /// The game time in seconds (CMainSystem::GetGameTime); a check may set its own clock. A perf gate session counts its
    /// frames (HudScene.GateTickMs), so the entries' last uses are the same every session.
    /// </summary>
    public static Func<double> Clock = Ui.HudScene.GateTickMs is { } gateTickMs ? () => gateTickMs() / 1000.0 : () => Time.GetTicksMsec() / 1000.0;

    /// <summary>
    /// Whether <see cref="Tick"/> sweeps once a minute: not in a perf gate session, which runs its one sweep at a fixed gate
    /// step (HudScene.GateStep), outside every measured window.
    /// </summary>
    public static bool TimerSweeps = Ui.HudScene.GateTickMs == null;

    /// <summary>The fields' hold on the models they use; disposing it lets the sweep drop them.</summary>
    public sealed class Lease : IDisposable
    {
        readonly List<Entry> held = new();
        internal void Hold(Entry e) { e.Leases++; held.Add(e); }
        public void Dispose()
        {
            foreach (var e in held) e.Leases--;
            held.Clear();
        }
    }

    /// <summary>A texture by its resolved archive/entry (lower case), loaded on a miss. A failed load is not kept.</summary>
    public static Texture2D Texture(PackSet packs, string key, CacheClass cls, Func<Texture2D> load)
    {
        var e = Find(textures, packs, key, cls);
        if (e != null) return (Texture2D)e.Data;
        var t = load();
        if (t != null) textures[(packs, key)] = new Entry { Data = t, Class = cls, LastUse = Clock(), Field = fieldLoads };
        return t;
    }

    /// <summary>A model's data by its resolved archive/entry (lower case), loaded on a miss and held by the lease. A failed
    /// load (null) is not kept.</summary>
    public static T Model<T>(PackSet packs, string key, CacheClass cls, Lease lease, Func<T> load) where T : class
    {
        var e = Find(models, packs, key, cls);
        if (e == null)
        {
            var v = load();
            if (v == null) return null;
            models[(packs, key)] = e = new Entry { Data = v, Class = cls, LastUse = Clock(), Field = fieldLoads };
        }
        lease?.Hold(e);
        return (T)e.Data;
    }

    /// <summary>Whether a model or a texture is kept, without a use (its last use and class stay).</summary>
    public static bool HasModel(PackSet packs, string key) => models.ContainsKey((packs, key));
    /// <summary>A kept model, without a use (as <see cref="HasModel"/>); null when it is not kept or is no <typeparamref name="T"/>.</summary>
    public static T Peek<T>(PackSet packs, string key) where T : class => models.TryGetValue((packs, key), out var e) ? e.Data as T : null;
    public static bool HasTexture(PackSet packs, string key) => textures.ContainsKey((packs, key));

    /// <summary>The keys of the textures kept for a pack set, as they are now (main thread; a worker reads the copy).</summary>
    public static List<string> TextureKeys(PackSet packs)
    {
        var keys = new List<string>(textures.Count);
        foreach (var k in textures.Keys) if (k.Item1 == packs) keys.Add(k.Item2);
        return keys;
    }

    /// <summary>A use of a model already taken (the client's Load on a cache hit): refreshes its last use and lowers its class
    /// to the asked one, held by the lease if there is one; nothing when it is not kept.</summary>
    public static void Touch(PackSet packs, string key, CacheClass cls, Lease lease = null)
    {
        if (Find(models, packs, key, cls) is { } e) lease?.Hold(e);
    }

    /// <summary>The textures a kept model loads only while it plays (<paramref name="keys"/>, null for none): as long as a lease
    /// holds the model they count as used, though no material refers to them yet.</summary>
    public static void KeepTextures(PackSet packs, string key, string[] keys)
    {
        if (models.TryGetValue((packs, key), out var e)) e.Textures = keys;
    }

    // marks the textures the models in use name, for the pass that follows (which takes the mark off)
    static void HoldTextures()
    {
        foreach (var (k, e) in models)
            if (e.Leases > 0 && e.Textures != null)
                foreach (var t in e.Textures) if (textures.TryGetValue((k.Item1, t), out var at)) at.Held = true;
    }

    static Entry Find(Dictionary<(PackSet, string), Entry> d, PackSet packs, string key, CacheClass cls)
    {
        StartTicking();
        if (!d.TryGetValue((packs, key), out var e)) return null;
        e.LastUse = Clock();
        e.Field = fieldLoads;
        if (cls < e.Class) e.Class = cls;
        return e;
    }

    static void StartTicking()
    {
        if (ticking) return;
        ticking = true;
        if (double.IsNaN(lastSweep)) lastSweep = Clock();
        if (Engine.GetMainLoop() is SceneTree tree) tree.ProcessFrame += Tick;
    }

    /// <summary>OnTick: the sweep, once its minute has passed.</summary>
    public static void Tick()
    {
        if (!TimerSweeps) return;
        double now = Clock();
        if (double.IsNaN(lastSweep)) { lastSweep = now; return; }
        if (now - lastSweep < SweepIntervalSec) return;
        lastSweep = now;
        Sweep(now);
    }

    /// <summary>The game goes to the background: the entries nothing holds go now, not when their time is over (it would be by the
    /// time the player is back). Those of the classes that never expire stay.</summary>
    public static void LetGoUnused() => Sweep(Clock(), 0);

    /// <summary>One sweep pass at <paramref name="now"/> (Sweep's body, without its timer).</summary>
    public static void Sweep(double now) => Sweep(now, LifetimeSec);

    // lifetime: how long an entry nothing holds stays after its last use
    static void Sweep(double now, double lifetime)
    {
        foreach (var (k, e) in models)
        {
            if (e.Data is IDrawn { Drawn: true }) { e.LastUse = now; continue; }
            bool expired = Expired(e, now, lifetime);
            if (e.Data == null || (e.Leases <= 0 && expired)) dropped.Add(k);
        }
        foreach (var k in dropped) models.Remove(k);
        dropped.Clear();
        HoldTextures();
        foreach (var (k, e) in textures)
        {
            if (e.Data is not Texture2D t || !GodotObject.IsInstanceValid(t)) { dropped.Add(k); continue; }
            bool held = e.Held || t.GetReferenceCount() > 1;
            e.Held = false;
            if (held) e.LastUse = now;
            if (!held && Expired(e, now, lifetime)) dropped.Add(k);
        }
        foreach (var k in dropped) textures.Remove(k);
        dropped.Clear();
    }

    /// <summary>
    /// A field has loaded (Field's EndLoad): drops the entries of classes 3 to 5 that nothing holds (no field's lease, a
    /// texture no material refers to) and that were last used before the previous field load, then counts this load. The
    /// timed sweep is unchanged.
    /// </summary>
    public static void FieldLoaded()
    {
        int keepFrom = fieldLoads - 1;
        foreach (var (k, e) in models)
        {
            if (e.Data is IDrawn { Drawn: true }) { e.Field = fieldLoads; continue; }
            if (e.Data == null || (e.Leases <= 0 && e.Class >= CacheClass.OtherSkill && e.Field < keepFrom)) dropped.Add(k);
        }
        foreach (var k in dropped) models.Remove(k);
        dropped.Clear();
        HoldTextures();
        foreach (var (k, e) in textures)
        {
            if (e.Data is not Texture2D t || !GodotObject.IsInstanceValid(t)) { dropped.Add(k); continue; }
            bool held = e.Held || t.GetReferenceCount() > 1;
            e.Held = false;
            if (held) e.Field = fieldLoads;
            else if (e.Class >= CacheClass.OtherSkill && e.Field < keepFrom) dropped.Add(k);
        }
        foreach (var k in dropped) textures.Remove(k);
        dropped.Clear();
        fieldLoads++;
    }

    static bool Expired(Entry e, double now, double lifetime) => e.Class switch
    {
        CacheClass.NotCache => true,
        CacheClass.ForceKeep or CacheClass.MySkill => false,
        _ => e.LastUse + lifetime < now || lifetime <= 0,
    };

    /// <summary>The counts of kept models and textures, for checks.</summary>
    public static (int Models, int Textures) Count => (models.Count, textures.Count);

    /// <summary>ClearNifCache / ClearTextureCache: everything goes (the client: shutdown and the ClearCaches command; here the quit path, GameFlow._ExitTree, and checks).</summary>
    public static void Clear()
    {
        models.Clear();
        textures.Clear();
    }
}
