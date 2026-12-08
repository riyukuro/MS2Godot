using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Ui;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/random_target_field_reset.tscn): leaving a field (LiveSession.LeaveField, called on
/// RequestFieldEnter and GameToGame) stops and clears RandomTargetEffects (CRandomTargetEffectController, recreated on
/// every map load in WorldService::LoadMap, worldservice_1.cpp:3324) so old-field sequence/flicker targets never keep
/// ticking after a field transition. Quits with 0 when clean, else 1.
/// </summary>
public partial class RandomTargetFieldResetCheck : Node
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    sealed class ProbeHost : IRandomTargetEffectHost
    {
        public readonly HashSet<int> Active = new();
        public int DestroyCalls;
        public void Create(int objectId, string effectName) => Active.Add(objectId);
        public void SetVisible(int objectId, bool visible) { }
        public void Destroy(int objectId) { Active.Remove(objectId); DestroyCalls++; }
    }

    public override void _Ready()
    {
        var fails = new List<string>();
        var session = new LiveSession { Name = "LiveSession" };
        AddChild(session);

        var host = new ProbeHost();
        session.RandomTargetEffects.Host = host;
        session.RandomTargetEffects.StartSequence(new[] { 10, 20 }, "CH/Common/Eff_Common_LevelUp_01.xml", 1000);
        session.RandomTargetEffects.Update(1301);

        if (session.RandomTargetEffects.Mode != 1 || session.RandomTargetEffects.Index != 1 || host.Active.Count != 2)
            fails.Add($"setup failed: mode={session.RandomTargetEffects.Mode} index={session.RandomTargetEffects.Index} active={host.Active.Count}");

        typeof(LiveSession).GetMethod("LeaveField", Any)!.Invoke(session, null);

        if (session.RandomTargetEffects.Mode != 0)
            fails.Add($"mode after LeaveField is {session.RandomTargetEffects.Mode}, expected 0");
        if (session.RandomTargetEffects.SequenceIds.Count != 0 || session.RandomTargetEffects.FlickerIds.Count != 0)
            fails.Add($"stale ids left after LeaveField: seq={session.RandomTargetEffects.SequenceIds.Count} flk={session.RandomTargetEffects.FlickerIds.Count}");
        if (session.RandomTargetEffects.SequenceEffect.Length != 0 || session.RandomTargetEffects.FlickerEffect.Length != 0)
            fails.Add($"stale effects left after LeaveField: '{session.RandomTargetEffects.SequenceEffect}' / '{session.RandomTargetEffects.FlickerEffect}'");
        if (session.RandomTargetEffects.Host != null)
            fails.Add("RandomTargetEffects.Host was not cleared by LeaveField");
        if (host.Active.Count != 0 || host.DestroyCalls < 2)
            fails.Add($"old host effects were not destroyed: active={host.Active.Count} destroys={host.DestroyCalls}");

        session.RandomTargetEffects.Update(2000);
        if (session.RandomTargetEffects.Mode != 0 || session.RandomTargetEffects.Index != 0)
            fails.Add($"kept ticking after LeaveField: mode={session.RandomTargetEffects.Mode} index={session.RandomTargetEffects.Index}");

        GD.Print($"random target field reset: {fails.Count} failures");
        foreach (var f in fails) GD.PrintErr("random target field reset: FAIL " + f);
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
