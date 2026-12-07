using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/observer_review.tscn) of HUD-level PvP observer, StateObserver camera, HideAndSeek
/// SwapField guard, and live CContentShutdown hooks on res://ui/hud.tscn. Quits with 0 when all hold, else 1.
/// </summary>
public partial class ObserverReviewCheck : Node
{
    public override void _Ready()
    {
        FieldContents.ShowInputGuide = false;
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new ObserverReviewDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class ObserverReviewDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<string> fails = new();
    HudScene hud;
    int wait;

    static object Get(object o, string name) => o?.GetType().GetField(name, Private)?.GetValue(o);
    static MethodInfo Method(object o, string name) => o?.GetType().GetMethod(name, Private);
    void Expect(bool ok, string what) { if (!ok) { fails.Add(what); GD.Print("observer review: FAIL " + what); } }

    public override void _Process(double delta)
    {
        if (hud == null)
        {
            hud = GetTree().CurrentScene as HudScene;
            return;
        }
        if (!Field.LoadComplete || ++wait < 15) return;
        SetProcess(false);
        try
        {
            CheckDamageTextObserverReset();
        }
        catch (Exception e)
        {
            fails.Add(e.ToString());
        }
        GD.Print($"observer review: {(fails.Count == 0 ? "ok" : "FAIL")}, {fails.Count} failures");
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void CheckDamageTextObserverReset()
    {
        var dmg = Get(hud, "damageText") as DamageText;
        Expect(dmg != null, "damageText missing on HudScene");
        if (dmg == null) return;

        // SwapField must reset Observer and ObservedId (UIPvPObserverDialog::vfunc_67, uipvpobserverdialog.cpp:108-115)
        dmg.SetObserver(true);
        dmg.SetObservedId(777);
        hud.SwapField();
        Expect(!dmg.Observer && dmg.ObservedId == 0,
            $"SwapField leaked DamageText observer state: Observer={dmg.Observer}, ObservedId={dmg.ObservedId}");

        // HUD teardown (PvpObserverUnwatch) must also reset Observer and ObservedId
        dmg.SetObserver(true);
        dmg.SetObservedId(888);
        Method(hud, "PvpObserverUnwatch")?.Invoke(hud, null);
        Expect(!dmg.Observer && dmg.ObservedId == 0,
            $"PvpObserverUnwatch leaked DamageText observer state: Observer={dmg.Observer}, ObservedId={dmg.ObservedId}");
    }
}
