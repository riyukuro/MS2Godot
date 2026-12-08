using System;
using System.Collections.Generic;
using System.Reflection;
using System.Xml.Linq;
using Godot;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/reactor_create_check.tscn): LiveSession.CheckCreateReactor reads the daily reward count
/// (list 0, type 0x76d) from LiveSession.UserValues (g_attendTable, reactor.cpp:577-580) and counts StateSkill (0x10)
/// from OwnSkillStateRunsOf in BuildReactorCreateEnv (FUN_140b7a5e0, reactor.cpp:585-596). Quits with 0 when clean, else 1.
/// </summary>
public partial class ReactorCreateCheck : Node
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public override void _Ready()
    {
        var fails = new List<string>();
        var session = new LiveSession { Name = "LiveSession" };
        AddChild(session);

        var player = new Player { Name = "Player" };
        AddChild(player);
        player.SetProcess(false);
        player.SetPhysicsProcess(false);

        var table = new ReactorTable(
            XDocument.Parse("<ms2><reactorState id='1' idleAni='Idle_A'/></ms2>"),
            XDocument.Parse("<ms2><reactor id='10' reactorStateList='1'/><reactor id='30' reactorStateList='1' gameEventId='900051'/></ms2>"));

        long fakeNow = 1000;
        var userValues = new GameEventUserValues(() => fakeNow);

        typeof(LiveSession).GetField("selfObject", Any)!.SetValue(session, 1);
        typeof(LiveSession).GetField("player", Any)!.SetValue(session, player);
        typeof(LiveSession).GetField("reactors", Any)!.SetValue(session, new FieldReactors(table));
        typeof(LiveSession).GetField("reactorTableTried", Any)!.SetValue(session, true);
        typeof(LiveSession).GetField("userValues", Any)!.SetValue(session, userValues);

        // Active reactor event 900051 on field 0 (offline FieldId ?? 0) with MaxCount = 2.
        session.ReactorRules.Apply(new GameEventMessage(0, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false)
        {
            ReactorEvents = new[] { new ReactorEvent(1, 900051, 2, 0, new uint[] { 0 }) },
        });

        // #1: Unexpired GameEventUserValue (list 0, type 0x76d, id 900051, value "2") refuses with error 6.
        session.UserValues.Apply(new GameEventUserValueMessage(0, 0, new[] { new GameEventVariable(0x76d, 900051, "2", fakeNow + 60) }));
        int errDaily = session.CheckCreateReactor(30);
        if (errDaily != 6)
            fails.Add($"daily count at cap: CheckCreateReactor(30) returned {errDaily}, expected 6");

        // Once server time passes expiry, daily count falls back to 0 (< MaxCount) and no longer refuses with 6.
        fakeNow = 1061;
        int errExpired = session.CheckCreateReactor(30);
        if (errExpired == 6)
            fails.Add($"expired daily count still refused with 6 (returned {errExpired})");

        // #2: Active skill cast (OwnSkillStateRunsOf == true -> StateSkill 0x10) while body is Idle refuses with error 2.
        session.OwnSkillStateRunsOf = () => true;
        int errSkill = session.CheckCreateReactor(10);
        if (errSkill != 2)
            fails.Add($"active skill state: CheckCreateReactor(10) returned {errSkill}, expected 2");

        // When no skill state runs and body is Idle, CheckCreateAction passes (does not refuse with 2).
        session.OwnSkillStateRunsOf = () => false;
        int errIdle = session.CheckCreateReactor(10);
        if (errIdle == 2)
            fails.Add($"idle without skill state refused with 2 (returned {errIdle})");

        GD.Print($"reactor create check: {fails.Count} failures");
        foreach (var f in fails) GD.PrintErr("reactor create check: FAIL " + f);
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
