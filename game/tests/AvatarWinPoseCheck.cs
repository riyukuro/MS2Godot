using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/avatar_win_pose.tscn) of the window avatar's win pose (AvatarView.PlayWinPose,
/// UIAvatarPC::FUN_1418bc790(14, 85) on an AvatarPC of m_nType 0: StateWaitingSelect::vfunc_2(0x55), statewaitingselect.cpp:126-131),
/// on the offline starter look (a weapon, no combat stance, no live session):
/// <list type="bullet">
/// <item>before the pose the weapons are sheathed and no face is made;</item>
/// <item>the pose puts the weapons in the hands, whatever the own combat state (there is none here), and plays Attack_Idle_A behind
/// the held weapon prefix, looping;</item>
/// <item>the face rests on "defaultBattle" and keeps ticking without an emotion (_Process ticks the face on its own).</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Prints "avatar win pose: ok" and quits 0, else 1.
/// </summary>
public partial class AvatarWinPoseCheck : Node3D
{
    AvatarView view;
    readonly List<string> fails = new();
    int frames;

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var control = new AvatarControl(new AvatarRotateLimit(0, 360), 0, 0, AvatarControl.PlayerStartZ);
        view = AvatarView.Create(packs, Settings.NifXml, new Vector2I(256, 256), control);
        if (view == null) { fails.Add("no avatar view"); Finish(); return; }
        AddChild(view);
        Expect(!view.WeaponsHeld, "before the pose the weapons are in the hands");
        Expect(view.FaceRest == "-", "before the pose a face is made");
    }

    public override void _Process(double delta)
    {
        if (view == null) return;
        if (++frames == 3)
        {
            try
            {
                view.PlayWinPose();
                Expect(view.WeaponsHeld, "the win pose did not put the weapons in the hands");
                Expect(view.FaceRest == "defaultBattle", $"the face rests on '{view.FaceRest}', not defaultBattle");
                string seq = view.PlayingSequence;
                Expect(seq.EndsWith("attack_idle_a", StringComparison.Ordinal), $"the win pose plays '{seq}', not Attack_Idle_A");
                GD.Print($"avatar win pose: sequence {seq}, weapons held {view.WeaponsHeld}, face rest {view.FaceRest}");
            }
            catch (Exception e) { fails.Add(e.ToString()); }
        }
        else if (frames == 20)
        {
            Expect(view.FaceRest == "defaultBattle", $"after 20 frames the face rests on '{view.FaceRest}'");
            Expect(view.PlayingSequence.EndsWith("attack_idle_a", StringComparison.Ordinal), $"after 20 frames the pose is '{view.PlayingSequence}'");
            Finish();
        }
    }

    void Finish()
    {
        SetProcess(false);
        GD.Print($"avatar win pose: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
