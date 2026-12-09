using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2Godot.Movement;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/equip_follow.tscn): <see cref="EquipFollow"/>, the one follow of the worn kfm models that the
/// own pc and a remote pc share, against the formula each of them carried inline before (the kf's own name, the prefix test
/// of <see cref="Ms2.Ui.SequenceResolve.Request"/>, <see cref="EquipApplier.FollowKfms"/>). Two male bodies wear the orb
/// (15600514, a kfm weapon) with their own ActionAnims; the first follows through two EquipFollow instances (the own pc's and
/// a remote pc's: one body each), the second through the inline formula. For each sequence key of the body, at two speeds
/// and with and without a skill motion's weapon sequence, the asked name and the sequence each worn kfm model plays must be
/// equal. Quits with 0 when all hold, else 1.
/// </summary>
public partial class EquipFollowCheck : Node3D
{
    int frame;
    bool done;
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Process(double delta)
    {
        if (done) return;
        if (++frame != 2) return;
        try { Run(); }
        catch (System.Exception ex) { Check(false, "threw " + ex); }
        Finish();
    }

    (Node3D Visual, AnimationPlayer Anim, ActionAnims Anims) Body(PackSet packs, ModelBuilder builder, ModelData md, string name)
    {
        var visual = builder.Build(md, name);
        AddChild(visual);
        new EquipApplier(packs, builder) { Palettes = new Look.ColorPalettes(packs) }
            .Apply(visual, md, 0, new[] { new EquipItem { Id = 15600514, Slot = EquipSlot.RH } });
        var anim = visual.GetNodeOrNull<AnimationPlayer>("Model/AnimationPlayer");
        var anims = anim == null ? null : ActionAnims.Body(packs, builder, md, anim, "male");
        return (visual, anim, anims);
    }

    void Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var md = builder.LoadModel("male/m_body.nif");
        var a = Body(packs, builder, md, "a");
        var b = Body(packs, builder, md, "b");
        var c = Body(packs, builder, md, "c");
        Check(a.Anim != null && a.Anims != null, "no body animation player");
        if (a.Anim == null || a.Anims == null) return;
        int worn = EquipApplier.KfmPlaying(a.Anim.GetParent()).Count();
        Check(worn > 0, "the orb made no kfm follow on the body");
        var own = new EquipFollow();
        var remote = new EquipFollow();
        var names = a.Anims.Kf.Keys.ToList();
        names.AddRange(new[] { "Idle_A", "Walk_A", "Run_A", "Attack_Idle_A", "Jump_Down_A" });
        // the lists of a freshly loaded body hold only the sequences loaded so far: ask each name's key first
        int compared = 0, differing = 0;
        System.Func<string, bool> bHas = n => b.Anims.Sequence(n, false) != null;
        foreach (string prefix in new[] { "", "OneHand_", "Orb_", "TwoHand_" })
        foreach (string seq in new[] { "Idle_A", "Walk_A", "Run_A", "Attack_Idle_A", "Jump_Down_A", "Attack_01_A", "Attack_02_A", "Skill_Fire_A", "Emotion_Hello_A", "Dead_A" })
        foreach (float speed in new[] { 1f, 1.5f })
        foreach (string weaponSeq in new[] { "", "Skill_Orb_A" })
        {
            string keyA = a.Anims.Played(seq, prefix), keyB = b.Anims.Played(seq, prefix), keyC = c.Anims.Played(seq, prefix);
            Check(keyA == keyB && keyA == keyC, $"{prefix}{seq}: played key differs ({keyA}, {keyB}, {keyC})");
            if (keyA == null) continue;
            own.Follow(a.Anim, a.Anims, keyA, speed, weaponSeq, prefix);
            remote.Follow(c.Anim, c.Anims, keyC, speed, weaponSeq, prefix);
            // the inline formula of the own and the remote pc before the shared follow
            string played = b.Anims.Kf.TryGetValue(keyB, out var kf) && !string.IsNullOrEmpty(kf.Name) ? kf.Name : keyB;
            string asked = Ms2.Ui.SequenceResolve.Request(played, prefix, bHas);
            EquipApplier.FollowKfms(b.Anim.GetParent(), weaponSeq, prefix, asked, speed);
            string pa = Playing(a.Anim), pb = Playing(b.Anim), pc = Playing(c.Anim);
            compared++;
            if (own.Asked != asked || remote.Asked != asked || pa != pb || pc != pb)
            {
                differing++;
                if (differing <= 5) fails.Add($"prefix '{prefix}' seq {seq} speed {speed} weapon '{weaponSeq}': asked {own.Asked}/{remote.Asked}/{asked}; playing {pa} / {pc} / {pb}");
            }
        }
        Check(compared > 0, "nothing compared");
        GD.Print($"equip follow: {compared} follows compared, {differing} differing, {worn} worn kfm models");
        // a body without sequences follows nothing
        var none = new EquipFollow();
        none.Follow(null, a.Anims, "x", 1f, "", "");
        none.Follow(a.Anim, null, "x", 1f, "", "");
        Check(none.Asked == null, "a follow without a body or its sequences asked a name");
    }

    static string Playing(AnimationPlayer body) =>
        string.Join(",", EquipApplier.KfmPlaying(body.GetParent()).Select(k => k.Playing ?? "-"));

    void Finish()
    {
        done = true;
        foreach (var f in fails) GD.PrintErr("equip follow: " + f);
        GD.Print(fails.Count == 0 ? "equip follow: ok" : $"equip follow: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
