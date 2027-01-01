using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/pvp_first_result.tscn): the first team battle since the HUD came, with nobody having opened its result
/// before. The dialog 0x4ed2 exists from the start (RegisterDialog, uiservice.cpp:2522), so Pvp 0x6b gives it the own team and 0x6e the
/// winner and the reward before it opens; its close then sends Pvp 0x6e once. A second battle right behind starts without them.
/// Quits with 0 when all checks pass, else 1.
/// </summary>
public partial class PvpFirstResultCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new PvpFirstResultDriver());
    }
}

/// <summary>Driver at the tree's root, so it outlives the change into res://ui/hud.tscn.</summary>
public partial class PvpFirstResultDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<string> fails = new();
    readonly ulong startMs = Time.GetTicksMsec();
    LiveSession session;
    int wait;

    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    void Finish()
    {
        if (LiveSession.Instance == session)
        {
            typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
            session.Free();
        }
        foreach (var f in fails) GD.Print("pvp_first_result FAIL: " + f);
        GD.Print(fails.Count == 0 ? "pvp_first_result OK" : $"pvp_first_result {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
        SetProcess(false);
    }

    public override void _Ready()
    {
        session = new LiveSession();
        typeof(LiveSession).GetField("selfObject", Private)!.SetValue(session, 1);
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 240_000) { fails.Add("timed out"); Finish(); return; }
        if (GetTree().CurrentScene is not HudScene hud || !Field.LoadComplete || ++wait < 30) return;
        try { Battles(hud); }
        catch (Exception e) { fails.Add(e.ToString()); }
        Finish();
    }

    void Battles(HudScene hud)
    {
        var d = hud.PvpTeamDialogs;
        Check(hud.TeamResultDialog == null, "precondition: no result is open");
        d.OnTeam(new PvpTeamReset());
        d.OnTeam(new PvpTeamScores(12, 34));
        Check(hud.TeamResultDialog == null, "the start of a battle opened its result");
        d.OnTeam(new PvpTeamResult(PvpTeamTables.BlueTeam, 3));
        if (hud.TeamResultDialog is not { } c) { fails.Add("the end of the battle did not open its result"); return; }
        Check((c.WinTeam, c.Count) == (2, 3), $"the first battle's end: winner {c.WinTeam}, {c.Count} of the reward, not 2 and 3");
        Check(c.LastRewardText.Length > 0, "the first battle's end has no line for the reward");
        var sent = new List<byte>();
        c.Send = p => { if (p is PvpRequest r) sent.Add(r.Mode); };
        c.CloseAtOnce();
        Check(string.Join(",", sent) == "110", $"its close sent [{string.Join(",", sent)}], not the one leave");
        Check(hud.TeamResultDialog == null, "the result stays open");

        d.OnTeam(new PvpTeamReset());
        Check((c.WinTeam, c.Count) == (0, -1), "the next battle starts with the last one's winner");
        d.OnTeam(new PvpTeamResult(0, 0));
        Check(ReferenceEquals(hud.TeamResultDialog, c) && (c.WinTeam, c.Count) == (0, 0), "the second battle's end is not shown");
        c.CloseAtOnce();
    }
}
