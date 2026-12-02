using System;
using System.Collections.Generic;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_pitch.tscn) that another PC's effect owner carries that PC's sound pitch
/// (PCBase::GetSoundPitch through NoticeMessage::GetObjectCode, noticemessageaccessors.cpp:47-53): a node registered with a buff list
/// of a held soundPitch effect gives <see cref="EffectOwners.Of"/> that pitch for the node, an unregistered node and a place give 0,
/// and a sound part's parent without a model (no skeleton, no dummies) is the actor itself
/// (<see cref="EffectAttach.SoundParent"/>, soundeventmgr.cpp:514-534). Quits with 0 when it holds, else 1.
/// </summary>
public partial class RemotePitchCheck : Node
{
    readonly List<string> fails = new();
    int frames;

    public override void _Ready()
    {
        try { Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
    }

    void Expect(string what, object got, object want)
    {
        bool ok = Equals(got, want);
        GD.Print($"remote pitch: {what} = {got} want {want} {(ok ? "ok" : "WRONG")}");
        if (!ok) fails.Add($"{what}: {got}, want {want}");
    }

    void Run()
    {
        var level = new AdditionalLevelData { SoundPitch = 3 };
        var buffs = new AdditionalBuffList((_, _) => level);
        Expect("held buff", buffs.Add(new BuffPacket(BuffPacket.Add, 5, 1, 5, 0, new BuffState(0, 1000, 1, 1, 1, 1), 0)), true);
        var body = new Node3D();
        var visual = new Node3D();
        var other = new Node3D();
        AddChild(body); AddChild(visual); AddChild(other);
        EffectOwners.Register(buffs, body, visual);
        Expect("pitch on the PC's body", EffectOwners.Of(0, body).SoundPitch, 3);
        Expect("pitch on the PC's visual", EffectOwners.Of(0, visual).SoundPitch, 3);
        Expect("pitch on another node", EffectOwners.Of(0, other).SoundPitch, 0);
        Expect("pitch at a place", EffectOwners.Of(0, null).SoundPitch, 0);
        Expect("sound parent without a model, named node", EffectAttach.SoundParent(body, "Bip01 R Hand") == body, true);
        Expect("sound parent, no name", EffectAttach.SoundParent(body, "") == body, true);
        Expect("sound parent, no actor", EffectAttach.SoundParent(null, "Scene Root") == null, true);
        body.Free(); visual.Free(); other.Free();
    }

    public override void _Process(double delta)
    {
        if (++frames < 3) return;
        foreach (var f in fails) GD.PrintErr("remote pitch: FAIL " + f);
        GD.Print(fails.Count == 0 ? "remote pitch: ok" : "remote pitch: FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
