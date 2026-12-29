using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_effect_hold.tscn, game data) that the textures of the npcs' effects stay as long as their field does
/// (EffectPreload.HoldsTextures), however long after the load a boss first uses a skill:
/// - in a field that finds the models of an npc's effects from the field before, with the effects shown by nothing for longer than the cache keeps
///   a texture, making all of them decodes none;
/// - a file that another player's effect listed first, or lists later, stays as well once an npc lists it; another player's alone does not;
/// - with the field gone the textures go.
/// -- --npcs a,b,.. names the npcs; -- --fields a,b,.. (or "all") instead counts, for each of these fields, the npcs, their effect files and the
/// textures its preload holds, with their size. Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcEffectHoldCheck : Node3D
{
    const int Boss = 23000101;
    readonly List<string> fails = new();
    PackSet packs;
    ModelBuilder builder;
    double now;
    int frames;

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    static string Arg(string name) => OS.GetCmdlineUserArgs() is var a && Array.IndexOf(a, name) is var i and >= 0 && i + 1 < a.Length ? a[i + 1] : null;

    public override void _Process(double delta)
    {
        if (++frames != 3) return;
        SetProcess(false);
        packs = PackSet.Shared(Settings.DataDir);
        builder = Builder();
        var clock = NifCache.Clock;
        now = clock();
        NifCache.Clock = () => now;
        try
        {
            if (Arg("--fields") is { } fields) Census(fields);
            else
            {
                foreach (int id in (Arg("--npcs") ?? $"{Boss},24000405,21001036,24000409").Split(',').Select(int.Parse)) Played(id);
                Orders();
            }
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        finally { NifCache.Clock = clock; NifCache.Clear(); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "npc effect hold: ok" : $"npc effect hold: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    ModelBuilder Builder() => new(ModelBuilder.SharedSpec(Settings.NifXml), packs) { TextureArchives = [.. FieldBuilder.FieldTextureArchives] };

    /// <summary>A field's preload of what <paramref name="list"/> lists, worked off; what it built is let go, as after its first frame.</summary>
    EffectPreload Field(NifCache.Lease lease, Action<EffectPreload> list)
    {
        var pre = new EffectPreload(packs, builder, lease);
        AddChild(pre);
        list(pre);
        while (pre.Step()) { }
        foreach (var made in pre.GetChildren()) made.Free();
        return pre;
    }

    void Later()
    {
        for (int i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        now += NifCache.LifetimeSec * 2;
        NifCache.Sweep(now);
    }

    void Played(int npc)
    {
        NifCache.Clear();
        builder = Builder();
        using var lease = new NifCache.Lease();
        // the first field that meets the npc keeps its textures by the effects it makes itself; the next one makes none, the models are there
        var pre = Field(lease, p => p.AddNpc(npc));
        pre.Free();
        Later();
        builder = Builder();
        pre = Field(lease, p => p.AddNpc(npc));
        if (pre.NpcFiles.Count == 0) { GD.Print($"npc effect hold: npc {npc} is not in this data"); pre.Free(); Expect(npc != Boss, $"npc {npc} lists no effect (the check sees nothing)"); return; }
        int loaded = NifCache.TextureKeys(packs).Count;
        Later();
        int stayed = NifCache.TextureKeys(packs).Count, made = 0;
        builder.DecodedKeys = new List<string>();
        foreach (var part in pre.NpcFiles.SelectMany(f => pre.Table.Get(f) ?? []))
        {
            if (part.Type == "nif" && !string.IsNullOrEmpty(part.EffectObjectKfm) && EffectObjectModel.Get(packs, builder, part.EffectObjectKfm) is { } model)
                builder.Build(model.Data, "Again", model.Meshes).Free();
            if (part.Strip is { NifPath: "" } strip)
                foreach (var name in strip.TexturesA.Concat(strip.TexturesB).Concat(strip.TexturesC).Append(strip.TexturePath))
                    if (EffectStripParam.TextureEntry(name) is { } entry) builder.TextureEntry(CombatLayer.EffectArchive, entry);
            if (part.Type != "nif" || part.FilePath is not { } file || !file.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)) continue;
            if (CombatLayer.SharedScene(packs, builder, file.Replace('\\', '/').ToLowerInvariant(), NifCache.CacheClass.DependTime, lease, "effect scene") is not { } scene) continue;
            var fx = new EffectInstance(scene, builder, 1f, 0, part.UseLighting, true, part.Duration <= 0) { Visible = false, ProcessMode = ProcessModeEnum.Disabled };
            AddChild(fx);
            fx.Free();
            made++;
        }
        var late = builder.DecodedKeys;
        builder.DecodedKeys = null;
        GD.Print($"npc effect hold: npc {npc}, {pre.NpcFiles.Count} files, {loaded} textures loaded, {stayed} there after the cache's time, {made} effects made again, {late.Count} textures decoded then");
        Expect(late.Count == 0, $"npc {npc}: {late.Count} textures were decoded when its effects were made after the cache's time: {string.Join(' ', late.Take(5))}");
        pre.Free();
        Later();
        int left = NifCache.TextureKeys(packs).Count;
        Expect(left == 0, $"npc {npc}: {left} textures stay when the field is gone");
    }

    void Orders()
    {
        const int npc = Ms2.Audio.SoundMusicEffectState.CasterNpc, other = Ms2.Audio.SoundMusicEffectState.CasterOtherPc;
        const string file = "ch/common/eff_resurrection_cast.xml";
        foreach (var (kinds, between, stays) in new (int[], bool, bool)[] { ([other], false, false), ([npc], false, true), ([other, npc], false, true), ([npc, other], false, true),
                     ([other, npc], true, true), ([npc, other], true, true) })
        {
            NifCache.Clear();
            builder = Builder();
            using var lease = new NifCache.Lease();
            var pre = Field(lease, p => { foreach (int kind in kinds) { p.AddFile(file, kind); while (between && p.Step()) { } } });
            int loaded = NifCache.TextureKeys(packs).Count;
            Later();
            int stayed = NifCache.TextureKeys(packs).Count;
            string what = $"{file} listed for {string.Join(" then ", kinds.Select(k => k == npc ? "an npc" : "another player"))}{(between ? ", the first worked off before" : "")}";
            Expect(loaded > 0, what + ": no texture was made ready (the check sees nothing)");
            Expect(stayed == (stays ? loaded : 0), $"{what}: {stayed} of {loaded} textures are there after the cache's time");
            pre.Free();
        }
    }

    void Census(string which)
    {
        var all = FieldData.Rows(packs).Select(r => FieldData.FromEntry(packs, r)).Where(f => !string.IsNullOrEmpty(f?.XBlock));
        var ids = which == "all" ? null : which.Split(',').Select(int.Parse).ToHashSet();
        var flats = new FlatLibrary(packs);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        GD.Print("field\tnpcs\tfiles\ttextures\theld\theld_kb");
        foreach (var fd in all)
        {
            if (ids != null ? !ids.Contains(fd.Id) : !seen.Add(fd.XBlock)) continue;
            FieldMap map;
            try { map = FieldMap.Load(packs, flats, fd.XBlock); }
            catch (Exception) { continue; }   // a field without its block file
            NifCache.Clear();
            builder = Builder();
            using var lease = new NifCache.Lease();
            var pre = Field(lease, p => p.AddFieldNpcs(map, World.FieldContents.Regions(packs), fd.Id));
            long bytes = 0;
            foreach (string key in pre.OverrideKeys)
                if (NifCache.Texture(packs, key, NifCache.CacheClass.DependTime, () => null)?.GetImage() is { } img) { bytes += img.GetDataSize(); img.Dispose(); }
            GD.Print($"{fd.Id}\t{pre.Npcs.Count()}\t{pre.NpcFiles.Count}\t{NifCache.TextureKeys(packs).Count}\t{pre.OverrideKeys.Count}\t{bytes / 1024}");
            pre.Free();
        }
    }
}
