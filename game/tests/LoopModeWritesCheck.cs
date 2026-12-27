using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/loop_mode_writes.tscn) that a play never changes the clip it plays (<see cref="ClipCache"/>):
/// the own PC's body plays one looping sequence once, ending it at its first pass (<see cref="SequenceKeys"/>, the way a
/// state moves on at the sequence's EndOfSequence), then plays the same clip on as a loop. The player is stepped by hand at a
/// fixed step. Through both plays the clip must stay the same object, keep its kf's cycle (a loop) and the player must not
/// clear its track caches; the once play must end at the first pass, not before; the loop play must still run after three
/// passes. Quits with 0 when all hold, else 1.
/// </summary>
public partial class LoopModeWritesCheck : Node3D
{
    AnimationPlayer anim;
    ActionAnims anims;
    string key;
    Animation clip;
    ulong clipId;
    double length, step, played;
    int frame, cleared, wraps, phase;
    double onceEnd = -1, prevPos;
    readonly SequenceKeys keys = new();
    bool changed;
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
        clip = anim.GetAnimation(key);
        clipId = clip.GetInstanceId();
        length = clip.Length;
        step = length / 20;
        anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        anim.Play(key);
        anim.CachesCleared += () => cleared++;
    }

    public override void _Process(double delta)
    {
        if (key == null) return;
        frame++;
        if (frame <= 5) { anim.Advance(step); if (frame == 5) cleared = 0; return; }   // the first frames build the caches once
        if (phase == 0)
        {
            // the once play: a state's sequence that moves on at its end
            if (anims.Sequence(key) != key) fails.Add($"the body lacks {key}");
            anim.Play(key);
            anim.Seek(0, true);
            keys.Begun(anim, key);
            played = 0;
            phase = 1;
            return;
        }
        anim.Advance(step);
        played += step;
        Check();
        if (phase == 1)
        {
            var told = keys.Take();
            for (int i = 0; i < told.Length; i++) keys.Told(i, told[i]);
            keys.Taken();
            if (keys.Ended) { onceEnd = played; phase = 2; keys.Dispose(); }
            else if (played > length * 3) { fails.Add($"the once play of {key} never ended ({played:0.00} s)"); phase = 2; }
            return;
        }
        if (phase == 2)
        {
            // the loop play of the same clip at another site: nothing to set, the clip loops by its cycle
            anim.Play(key);
            anim.Seek(0, true);
            played = 0; prevPos = 0; wraps = 0;
            phase = 3;
            return;
        }
        double pos = anim.CurrentAnimationPosition;
        if (pos < prevPos) wraps++;
        prevPos = pos;
        if (played < length * 3 + step / 2) return;
        bool runs = anim.IsPlaying() && anim.CurrentAnimation == key;
        GD.Print($"loop mode writes: {key} length {length:0.000} s; once ended at {onceEnd:0.000} s; loop play {wraps} passes, still playing {runs}; {cleared} cache clears, clip {clip.LoopMode}");
        if (onceEnd < length - step / 2 || onceEnd > length + 2 * step) fails.Add($"the once play ended at {onceEnd:0.000} s, want its first pass's end ({length:0.000} s)");
        if (!runs) fails.Add("the loop play stopped");
        if (wraps < 3) fails.Add($"the loop play made {wraps} passes, want 3");
        if (cleared != 0) fails.Add($"{cleared} cache clears, want 0 (no play writes the clip)");
        foreach (var f in fails) GD.PrintErr("loop mode writes: " + f);
        GD.Print(fails.Count == 0 ? "loop mode writes: OK" : "loop mode writes: FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
        key = null;
    }

    void Check()
    {
        if (changed) return;
        var now = anim.GetAnimation(key);
        if (now.GetInstanceId() != clipId) { fails.Add($"frame {frame}: {key} is another clip"); changed = true; }
        else if (now.LoopMode != Animation.LoopModeEnum.Linear) { fails.Add($"frame {frame}: {key} is {now.LoopMode}, want Linear (its kf's cycle)"); changed = true; }
    }
}
