using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/loop_mode_writes.tscn) that playing a body sequence clears the player's track caches only when
/// the play changes the clip's loop mode. The own PC's body plays one looped sequence 10 times with its own cycle, 10 times
/// once and 10 times with its own cycle again, one call per frame; the player's caches_cleared count must equal the number of
/// calls that changed the mode (at most 3), and the clip must end with its own cycle (a loop). Quits with 0 when all hold, else 1.
/// </summary>
public partial class LoopModeWritesCheck : Node3D
{
    AnimationPlayer anim;
    ActionAnims anims;
    string key;
    int frame, cleared, changes, calls;
    readonly List<string> fails = new();

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var (visual, player, body, bodyDir) = Look.PlayerLook.Build(builder, packs);
        AddChild(visual);
        anim = player;
        anims = ActionAnims.Load(packs, builder, body, anim, bodyDir);
        key = anims.Kf.Where(kv => kv.Value.Cycle == 0).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault();
        if (key == null) { GD.PrintErr("loop mode writes: the body has no looped sequence"); GetTree().Quit(1); return; }
        anim.Play(key);
        anim.CachesCleared += () => cleared++;
    }

    public override void _Process(double delta)
    {
        if (key == null) return;
        frame++;
        if (frame <= 5) { if (frame == 5) cleared = 0; return; }   // the first frames build the caches once
        if (frame <= 35)
        {
            var clip = anim.GetAnimation(key);
            var before = clip.LoopMode;
            string got = frame <= 15 || frame > 25 ? anims.SequenceOwnCycle(key) : anims.SequenceOnce(key);
            if (got != key) fails.Add($"frame {frame}: played {got}, want {key}");
            calls++;
            if (clip.LoopMode != before) changes++;
            return;
        }
        var mode = anim.GetAnimation(key).LoopMode;
        var lib = anim.GetAnimationLibrary("");
        int clips = 0, tracks = 0;
        foreach (var n in lib.GetAnimationList()) { clips++; tracks += lib.GetAnimation(n).GetTrackCount(); }
        GD.Print($"loop mode writes: body library {clips} clips {tracks} tracks; {key} {calls} plays, {changes} mode changes, {cleared} cache clears, ends {mode}");
        if (cleared != changes) fails.Add($"{cleared} cache clears, want {changes} (one per play that changed the loop mode)");
        if (changes > 3) fails.Add($"{changes} mode changes, want at most 3");
        if (mode != Animation.LoopModeEnum.Linear) fails.Add($"ends {mode}, want Linear (the kf's own cycle)");
        foreach (var f in fails) GD.PrintErr("loop mode writes: " + f);
        GD.Print(fails.Count == 0 ? "loop mode writes: OK" : "loop mode writes: FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
        key = null;
    }
}
