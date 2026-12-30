using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/effect_hold_frames.tscn) that a loading screen held for the effect preload is held for its work and not for
/// frames: at 20 frames a second, a slow phone's, a list of files whose scenes and textures are all there is through in a few
/// frames with <see cref="EffectPreload.WaitsWhenHeld"/>, and takes a frame or more per <c>PrepAhead</c> files without (what a
/// desktop's short frames keep). Quits with 0 when both hold, else 1.
/// </summary>
public partial class EffectHoldFramesCheck : Node3D
{
    PackSet packs;
    ModelBuilder builder;
    NifCache.Lease lease;
    List<(double, string)> keys;
    EffectPreload pre;
    readonly List<int> frames = new();
    int count;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        lease = new NifCache.Lease();
        var skills = SkillTable.For(packs);
        keys = Enumerable.Range(10300001, 400).SelectMany(id => EffectPreload.SkillFiles(skills, id, 1)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(48).Select(f => (0.0, "effect_" + f)).ToList();
        var first = Listed(true);
        while (first.Step()) { }     // reads, parses and decodes them all
        first.Free();
        Engine.MaxFps = 20;
        World.FieldContents.SettleHeldForPreload = true;
        pre = Listed(false);
    }

    EffectPreload Listed(bool waits)
    {
        var p = new EffectPreload(packs, builder, lease) { WaitsWhenHeld = waits };
        AddChild(p);
        p.AddBodyKeys(keys, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
        return p;
    }

    public override void _Process(double delta)
    {
        if (pre == null) return;
        if (pre.Pending > 0 && count < 1200) { count++; return; }
        frames.Add(count);
        count = 0;
        pre.Free();
        pre = null;
        if (frames.Count == 1) { pre = Listed(true); return; }
        World.FieldContents.SettleHeldForPreload = false;
        bool ok = keys.Count == 48 && frames[0] >= 5 && frames[1] <= 4;
        GD.Print($"effect hold frames: {keys.Count} files, {frames[0]} frames without waiting for a prep, {frames[1]} with: {(ok ? "PASS" : "FAIL")}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
