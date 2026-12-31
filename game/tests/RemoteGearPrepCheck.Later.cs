using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// The textures a worn effect loads with its first mesh particle, which out of view can come minutes after the dress
/// (EffectNif.CloneKeys, NifCache.KeepTextures):
/// - a wearer out of view past the cache's time and past three field loads: the textures are still kept, and the first
///   particle in view decodes none on the main thread;
/// - the effect kept but its textures gone (the first wearer left before a particle came): the next wearer's workers decode them;
/// - after the last wearer they go with the cache's time: nothing holds them longer.
/// </summary>
public partial class RemoteGearPrepCheck
{
    /// <summary>An item both data sets hold, its idle effect with a mesh-particle system.</summary>
    const int MeshParticleItem = 11304801;

    async System.Threading.Tasks.Task Later()
    {
        var clock = NifCache.Clock;
        bool timer = NifCache.TimerSweeps;
        NifCache.TimerSweeps = false;
        try { await LaterTextures(clock); }
        finally { NifCache.Clock = clock; NifCache.TimerSweeps = timer; }
    }

    async System.Threading.Tasks.Task LaterTextures(Func<double> clock)
    {
        NifCache.Clear();
        var b = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var applier = new EquipApplier(packs, b);
        var md = b.LoadModel("male/m_body.nif");
        var keys = LaterKeys(applier, b, MeshParticleItem);
        Check(keys.Count > 0, $"item {MeshParticleItem}: its idle effect has no mesh particle's texture");
        if (keys.Count == 0) return;

        int uid = 900_000;
        async System.Threading.Tasks.Task<Node3D> Dress()
        {
            var v = b.Build(md, "Male");
            v.Visible = false;   // out of view: its effects emit nothing
            AddChild(v);
            var items = new List<EquipItem> { new() { Id = MeshParticleItem, Uid = ++uid, Slot = EquipSlot.CP } };
            var p = applier.Prepare(items, 0, null);
            await Until(() => applier.Advance(p, false));
            applier.Take(p);
            applier.Apply(v, md, 0, items);
            applier.Release(p);
            for (int i = 0; i < 5; i++) await Frame();
            return v;
        }
        List<string> Gone() => keys.Where(k => !NifCache.HasTexture(packs, k)).ToList();
        static int Clones(Node3D v) => v.FindChildren(Ui.EffectNif.ParticlesNode + "*", "", true, false).OfType<EffectInstance>().Sum(f => f.OwnedCounts().Live);
        async System.Threading.Tasks.Task Show(Node3D v, string what)
        {
            Check(Clones(v) == 0, $"{what}: {Clones(v)} mesh particles out of view");
            b.DecodedKeys = new();
            v.Visible = true;
            await Until(() => Clones(v) > 0);
            var decoded = b.DecodedKeys.Where(keys.Contains).ToList();
            b.DecodedKeys = null;
            Check(Clones(v) > 0, $"{what}: no mesh particle came in view");
            Check(decoded.Count == 0, $"{what}: the first mesh particle decoded {string.Join(", ", decoded)} on the main thread");
        }

        // out of view past the cache's time and three fields, then in view
        b.DecodedKeys = new();
        var first = await Dress();
        Check(!b.DecodedKeys.Any(keys.Contains) && Gone().Count == 0, $"the dress decoded {b.DecodedKeys.Count(keys.Contains)} of the mesh particles' textures on the main thread and left out {Gone().Count} of {keys.Count}");
        NifCache.Sweep(clock() + 200);
        int swept = Gone().Count;
        for (int i = 0; i < 3; i++) NifCache.FieldLoaded();
        Check(Gone().Count == 0, $"worn out of view: {swept} of {keys.Count} mesh particle textures gone with the cache's time, {Gone().Count} after three field loads");
        await Show(first, "worn out of view for long");

        // nobody wears it: gone with the cache's time
        first.Free();
        await Frame();
        NifCache.Sweep(clock() + 1000);
        Check(Gone().Count == keys.Count, $"after the last wearer {keys.Count - Gone().Count} of {keys.Count} mesh particle textures are kept past the cache's time");

        // the wearer leaves late with no particle yet: the effect is kept from then, its textures from the dress
        var second = await Dress();
        NifCache.Clock = () => clock() + 100;
        second.Free();
        NifCache.Sweep(clock() + 150);
        int gone = Gone().Count;
        NifCache.Clock = clock;
        Check(gone == keys.Count, $"the check's own state: {gone} of {keys.Count} textures gone with the effect kept");
        b.DecodedKeys = new();
        var third = await Dress();
        Check(Gone().Count == 0 && !b.DecodedKeys.Any(keys.Contains), $"the next wearer of a kept effect: {Gone().Count} of {keys.Count} mesh particle textures not there after its dress");
        await Show(third, "the next wearer of a kept effect");
        third.Free();
        GD.Print($"remote gear prep: item {MeshParticleItem}: {keys.Count} textures of its first mesh particle kept while it is worn, {swept} gone with the time");
    }

    /// <summary>The keys of the textures the first mesh particles of the item's idle effect load.</summary>
    static HashSet<string> LaterKeys(EquipApplier applier, ModelBuilder b, int item)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var packs = PackSetOf(applier);
        foreach (var entry in IdleEntries(applier, Ms2.Formats.World.EffectTable.For(packs), item))
        {
            Ui.EffectNif.SearchEffects(b);
            keys.UnionWith(Ui.EffectNif.ReadOff(b, packs, entry).Later);
        }
        return keys;
    }

    const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
    static readonly System.Reflection.MethodInfo idleNamesOf = typeof(EquipApplier).GetMethod("IdleNamesOf", Hidden);
    static Ms2.Formats.Pack.PackSet PackSetOf(EquipApplier applier) => (Ms2.Formats.Pack.PackSet)typeof(EquipApplier).GetField("packs", Hidden).GetValue(applier);

    /// <summary>The nif entries of the item's idle effect (out of battle).</summary>
    static IEnumerable<string> IdleEntries(EquipApplier applier, Ms2.Formats.World.EffectTable effects, int item)
    {
        var args = new object[] { item, null };
        if (!(bool)idleNamesOf.Invoke(applier, args)) yield break;
        foreach (var name in new[] { "Idle", "CharacterIdle" })
        {
            string xml = (string)args[1].GetType().GetProperty(name).GetValue(args[1]);
            if (string.IsNullOrEmpty(xml) || effects.Get(xml) is not { } parts) continue;
            foreach (var part in parts)
                if (part.Type == "nif" && !string.IsNullOrEmpty(part.FilePath)
                    && !Ms2.Formats.World.EffectLod.PartSkipped(part.LodSkipLevel, Ms2.Formats.World.EffectLod.Step)
                    && PackSetOf(applier).Exists(Ui.EffectNif.EffectArchive, Ui.EffectNif.EntryOf(part.FilePath)))
                    yield return Ui.EffectNif.EntryOf(part.FilePath);
        }
    }
}
