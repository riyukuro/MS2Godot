using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/skill_compact_pad.tscn, game data) of <see cref="HudScene"/>'s compact skill control
/// gamepad wiring (uiskillcompactcontroldialog.cpp:272, :389-394; CKeyTable::FUN_1414319f0):
/// - opening the window with GameOptions.GamePad.Use on initializes skillCompact.KeySet to 2 (not 0);
/// - SkillCompactPadKeys keeps KeySet synced with GameOptions.GamePad.Use even before CapturingKey is true.
/// Quits 0 when all hold, else 1.
/// </summary>
public partial class SkillCompactPadCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new SkillCompactPadDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class SkillCompactPadDriver : Node
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly List<string> fails = new();
    bool ran;
    int ticks;

    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Process(double delta)
    {
        if (ran) return;
        if (GetTree().CurrentScene is not HudScene hud || !Field.LoadComplete)
        {
            if (++ticks > 1200) { Check(false, "timed out waiting for HudScene"); Done(); }
            return;
        }
        ran = true;
        bool prevPad = GameOptions.GamePad.Use;
        try
        {
            GameOptions.GamePad.Use = true;
            typeof(HudScene).GetMethod("OpenSkillCompact", Private)!.Invoke(hud, null);
            var sc = (SkillCompactControlController)typeof(HudScene).GetField("skillCompact", Private)!.GetValue(hud);
            Check(sc != null, "OpenSkillCompact did not create controller");
            if (sc != null)
            {
                Check(sc.KeySet == 2, $"OpenSkillCompact with gamepad on left KeySet={sc.KeySet}, want 2");

                var padPoll = typeof(HudScene).GetMethod("SkillCompactPadKeys", Private)!;
                GameOptions.GamePad.Use = false;
                padPoll.Invoke(hud, null);
                Check(sc.KeySet == 0, $"SkillCompactPadKeys did not sync KeySet to 0 while not capturing (got {sc.KeySet})");

                GameOptions.GamePad.Use = true;
                padPoll.Invoke(hud, null);
                Check(sc.KeySet == 2, $"SkillCompactPadKeys did not sync KeySet to 2 while not capturing (got {sc.KeySet})");
            }
        }
        finally
        {
            GameOptions.GamePad.Use = prevPad;
        }
        Done();
    }

    void Done()
    {
        foreach (var f in fails) GD.PrintErr("skill compact pad: " + f);
        GD.Print(fails.Count == 0 ? "skill compact pad: PASS" : $"skill compact pad: FAIL ({fails.Count})");
        SetProcess(false);
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
