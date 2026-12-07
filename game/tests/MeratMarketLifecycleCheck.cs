using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Ui.Shop;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/merat_market_lifecycle.tscn): opens and closes UIMeratMarketDialog 20 times on a live
/// HudScene + LiveSession (mixing settled closes and closes during the open tween followed by immediate reopen during the
/// close tween), then opens all three market dialogs (Meret Market, Register, Blueprint) and tears down the HUD (logout
/// while open). Verifies that LiveSession.MeratHeld subscriber count, LiveSession.MeretMarketBrowseReceived subscriber
/// count, stray AvatarView children on HudScene, and Godot ObjectCount all return to baseline. Quits 0 on pass, 1 on fail.
/// </summary>
public partial class MeratMarketLifecycleCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new MeratMarketLifecycleDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class MeratMarketLifecycleDriver : Node
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    LiveSession session;
    HudScene hud;
    int stage, cycle, warmupLeft, wait, failures;
    bool loggedMid;
    int baseMeratSubs, baseBrowseSubs;
    long baseObjects, baseNodes, baseRes, midObjects;
    readonly ulong startMs = Time.GetTicksMsec();

    static int CountDelegates(object target, Type stopBase)
    {
        if (target == null) return 0;
        int n = 0;
        for (var t = target.GetType(); t != null && t != stopBase; t = t.BaseType)
            foreach (var f in t.GetFields(Any | BindingFlags.DeclaredOnly))
                if (typeof(Delegate).IsAssignableFrom(f.FieldType) && f.GetValue(target) is Delegate d)
                    n += d.GetInvocationList().Length;
        return n;
    }

    static int CountNamedDelegate(object target, string fieldName)
    {
        if (target == null) return 0;
        for (var t = target.GetType(); t != null && t != typeof(Node); t = t.BaseType)
            if (t.GetField(fieldName, Any | BindingFlags.DeclaredOnly)?.GetValue(target) is Delegate d)
                return d.GetInvocationList().Length;
        return 0;
    }

    static int CountAvatarChildren(Node parent)
    {
        if (parent == null) return 0;
        int n = 0;
        for (int i = 0; i < parent.GetChildCount(); i++)
            if (parent.GetChild(i) is AvatarView) n++;
        return n;
    }

    static (long All, long Nodes, long Orphans, long Res) MonitorsNow()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return (
            (long)Performance.GetMonitor(Performance.Monitor.ObjectCount),
            (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount),
            (long)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount),
            (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount));
    }

    void Fail(string msg) { failures++; GD.PrintErr("merat lifecycle: FAIL " + msg); }

    void Finish(string summary)
    {
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
        session?.QueueFree();
        GD.Print($"merat lifecycle: {(failures == 0 ? "OK" : "FAIL")} {summary} (failures={failures})");
        GetTree().Quit(failures == 0 ? 0 : 1);
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 90_000) { Fail("timeout"); Finish("timeout"); return; }
        if (wait > 0) { wait--; return; }

        switch (stage)
        {
            case 0:
                if (GetTree().CurrentScene is not HudScene h) return;
                hud = h;
                session = new LiveSession { Name = "LiveSession" };
                typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
                baseMeratSubs = CountDelegates(session.MeratHeld, typeof(object));
                baseBrowseSubs = CountNamedDelegate(session, "MeretMarketBrowseReceived");
                // Warm up 4 open+close cycles so shared NIF/texture caches and As3View's bounded node pool reach steady state before baseline.
                warmupLeft = 4;
                stage = 11;
                break;

            case 11:
                if (warmupLeft-- > 0)
                {
                    if (hud.OpenMeratMarket() == null) { Fail("warmup OpenMeratMarket returned null"); Finish("warmup"); return; }
                    wait = 3;
                    stage = 12;
                }
                else
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    wait = 10;
                    stage = 1;
                }
                break;

            case 12:
                if ((warmupLeft & 1) == 0) hud.MeratMarketDialog?.CloseAtOnce();
                else hud.MeratMarketDialog?.Close();
                stage = 13;
                break;

            case 13:
                if (hud.MeratMarketDialog != null) return;
                wait = 2;
                stage = 11;
                break;

            case 1:
            {
                var m = MonitorsNow();
                baseObjects = m.All;
                baseNodes = m.Nodes;
                baseRes = m.Res;
                GD.Print($"merat lifecycle: baseline subs={baseMeratSubs}, browse={baseBrowseSubs}, objs={m.All} nodes={m.Nodes} orphans={m.Orphans} res={m.Res}");
                cycle = 0;
                stage = 2;
                break;
            }

            case 2:
                // 20 open/close cycles:
                // - even cycles: close during startOpen tween (2 frames), then wait for close tween to complete (OnEndClose -> Unloaded)
                // - odd cycles: close during startOpen tween (2 frames), then force CloseAtOnce() during close tween (1 frame later) and reopen immediately
                if (cycle == 10 && !loggedMid)
                {
                    loggedMid = true;
                    var m10 = MonitorsNow();
                    midObjects = m10.All;
                    GD.Print($"merat lifecycle: mid(10x) objs={m10.All} (delta {m10.All - baseObjects}) nodes={m10.Nodes} orphans={m10.Orphans} res={m10.Res}");
                }
                if (cycle < 20)
                {
                    var opened = hud.OpenMeratMarket();
                    if (opened == null) { Fail($"cycle {cycle}: OpenMeratMarket returned null"); Finish("cycle"); return; }
                    wait = 2; // still inside startOpen tween
                    stage = (cycle & 1) == 0 ? 3 : 4;
                }
                else
                {
                    wait = 6;
                    stage = 6;
                }
                break;

            case 3:
                // Close during open tween and wait for the close tween to finish unloading naturally.
                hud.MeratMarketDialog?.Close();
                stage = 5;
                break;

            case 4:
                // Close during open tween, then force CloseAtOnce() 1 frame later while close tween is still running.
                hud.MeratMarketDialog?.Close();
                wait = 1;
                stage = 10;
                break;

            case 10:
                hud.MeratMarketDialog?.CloseAtOnce();
                cycle++;
                wait = 1;
                stage = 2;
                break;

            case 5:
                if (hud.MeratMarketDialog != null) return; // wait for OnEndClose -> Unloaded
                cycle++;
                stage = 2;
                break;

            case 6:
                // Ensure the final open dialog is closed cleanly, then force GC and let Godot flush deferred unrefs over a few frames.
                hud.MeratMarketDialog?.CloseAtOnce();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                wait = 10;
                stage = 7;
                break;

            case 7:
            {
                int subsAfter20 = CountDelegates(session.MeratHeld, typeof(object));
                int hudAvatars = CountAvatarChildren(hud);
                var m20 = MonitorsNow();
                long objsAfter20 = m20.All;
                long objDelta = objsAfter20 - baseObjects;
                GD.Print($"merat lifecycle: after 20x cycles subs={subsAfter20} (base {baseMeratSubs}), hudAvatars={hudAvatars}, objs={objsAfter20} (delta {objDelta}) nodes={m20.Nodes} orphans={m20.Orphans} res={m20.Res}");
                if (subsAfter20 != baseMeratSubs)
                    Fail($"MeratHeld subscribers leaked after 20x open/close: got {subsAfter20}, expected {baseMeratSubs}");
                if (hudAvatars != 0)
                    Fail($"AvatarView leaked as direct child of HudScene: {hudAvatars}");
                if (m20.Nodes > baseNodes)
                    Fail($"ObjectNodeCount grew after 20x open/close: baseline={baseNodes}, after={m20.Nodes}");
                if (m20.Res > baseRes)
                    Fail($"ObjectResourceCount grew after 20x open/close: baseline={baseRes}, after={m20.Res}");
                if (objDelta > 64)
                    Fail($"ObjectCount grew after 20x open/close: baseline={baseObjects}, mid10={midObjects}, after={objsAfter20} (delta={objDelta})");

                // Now test logout while all three market dialogs are open.
                var mm = hud.OpenMeratMarket();
                var reg = hud.OpenMeratMarketRegister();
                var bp = hud.OpenBlueprintMarket();
                int subsWhileOpen = CountDelegates(session.MeratHeld, typeof(object));
                GD.Print($"merat lifecycle: logout test open mm={mm != null}, reg={reg != null}, bp={bp != null}, subsWhileOpen={subsWhileOpen}");
                if (mm == null) Fail("logout test: OpenMeratMarket returned null");
                if (subsWhileOpen <= baseMeratSubs) Fail($"logout test: expected subscribers while open > {baseMeratSubs}, got {subsWhileOpen}");
                wait = 2; // logout during open tween!
                stage = 8;
                break;
            }

            case 8:
                // Simulate logout: free HudScene while dialogs are still open (runs HudScene._ExitTree -> UnwatchSessionLeftovers).
                hud.QueueFree();
                hud = null;
                wait = 6;
                stage = 9;
                break;

            case 9:
            {
                int subsAfterLogout = CountDelegates(session.MeratHeld, typeof(object));
                int browseAfterLogout = CountNamedDelegate(session, "MeretMarketBrowseReceived");
                var ml = MonitorsNow();
                long objsAfterLogout = ml.All;
                GD.Print($"merat lifecycle: after logout subs={subsAfterLogout} (base {baseMeratSubs}), browse={browseAfterLogout} (base {baseBrowseSubs}), objs={objsAfterLogout} nodes={ml.Nodes} orphans={ml.Orphans} res={ml.Res}");
                if (subsAfterLogout != baseMeratSubs)
                    Fail($"MeratHeld subscribers leaked on logout while open: got {subsAfterLogout}, expected {baseMeratSubs}");
                if (browseAfterLogout != baseBrowseSubs)
                    Fail($"MeretMarketBrowseReceived leaked on logout while open: got {browseAfterLogout}, expected {baseBrowseSubs}");
                Finish($"subs={subsAfterLogout}/{baseMeratSubs} browse={browseAfterLogout}/{baseBrowseSubs} objs={objsAfterLogout}");
                break;
            }
        }
    }
}
