using System;
using System.Collections.Generic;
using System.Numerics;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// StateObserver (state 0x3f, client/ms2/stateobserver.cpp:135-568): enter/leave HUD &amp; body hide/restore,
/// WrapIndex, ObserveNext/ObservePrevious cycling and 0x3f exclusion, ObserveOther nearest pick, 300 ms switch
/// throttle and SpectateMushtopia mode 2 send, FollowTarget snap vs smooth step, NotifyKillPlayer follow, and
/// zero-allocation warm ticks.
/// </summary>
public class StateObserverTests
{
    static StateObserverController Make(List<ObservableProxy> proxies, List<IOutPacket> sent, List<string> events,
        Func<uint> clock, ref Vector3 ownerPos, Func<long, Vector3?> livePos = null)
    {
        var posBox = new[] { ownerPos };
        return new StateObserverController
        {
            NowMs = clock,
            FillProxies = dst => { for (int i = 0; i < proxies.Count; i++) dst.Add(proxies[i]); },
            FindLivePcPosition = livePos,
            GetOwnerPosition = () => posBox[0],
            SetOwnerPosition = p => posBox[0] = p,
            HideBody = h => events.Add(h ? "body:hide" : "body:show"),
            SetShadow = on => events.Add(on ? "shadow:on" : "shadow:off"),
            HideNameplate = () => events.Add("nameplate:hide"),
            CloseAllDialogs = () => events.Add("dialogs:close"),
            SetActionKeyEnabled = on => events.Add(on ? "action:on" : "action:off"),
            SetDamageEffectShown = on => events.Add(on ? "dmgfx:show" : "dmgfx:hide"),
            SetMainPlayerInfoShown = on => events.Add(on ? "info:show" : "info:hide"),
            SetQuestGuideVisible = on => events.Add(on ? "quest:show" : "quest:hide"),
            SetGameMenuVisible = on => events.Add(on ? "menu:show" : "menu:hide"),
            FlushSync = () => events.Add("sync:flush"),
            Send = p => sent.Add(p),
        };
    }

    [Test]
    public void WrapIndexMatchesClient()
    {
        Assert.That(StateObserverController.WrapIndex(0, 0), Is.EqualTo(-1));
        Assert.That(StateObserverController.WrapIndex(3, 0), Is.EqualTo(0));
        Assert.That(StateObserverController.WrapIndex(3, 3), Is.EqualTo(0));
        Assert.That(StateObserverController.WrapIndex(3, -1), Is.EqualTo(2));
        Assert.That(StateObserverController.WrapIndex(3, -4), Is.EqualTo(2));
    }

    [Test]
    public void EnterLeaveRestoresEverythingAndStaysActiveOnReenter0x3f()
    {
        var events = new List<string>();
        var pos = Vector3.Zero;
        uint t = 1000;
        var c = Make(new(), new(), events, () => t, ref pos);

        c.Enter(101);
        Assert.That(c.Active, Is.True);
        Assert.That(c.TargetId, Is.EqualTo(101));
        Assert.That(events, Is.EqualTo(new[]
        {
            "nameplate:hide", "body:hide", "shadow:off",
            "dialogs:close", "action:off", "dmgfx:hide", "info:hide", "quest:hide", "menu:hide"
        }));

        // Leave(0x3f) does nothing (stateobserver.cpp:296)
        events.Clear();
        c.Leave(StateObserverController.StateId);
        Assert.That(c.Active, Is.True);
        Assert.That(events, Is.Empty);

        // Re-entering 0x3f updates target without closing dialogs again
        c.Enter(202);
        Assert.That(c.TargetId, Is.EqualTo(202));
        Assert.That(events, Is.EqualTo(new[] { "nameplate:hide", "body:hide", "shadow:off" }));

        // Leave(1) restores every hidden flag cleanly
        events.Clear();
        c.Leave(1);
        Assert.That(c.Active, Is.False);
        Assert.That(c.TargetId, Is.EqualTo(0));
        Assert.That(events, Is.EqualTo(new[]
        {
            "body:show", "shadow:on", "action:on", "dmgfx:show", "info:show", "quest:show", "menu:show"
        }));
    }

    [Test]
    public void ObserveNextPreviousAndThrottleSkipObserversAndSendMode2()
    {
        var proxies = new List<ObservableProxy>
        {
            new(10, 1, "Alice", 1, new Vector3(0, 0, 0)),
            new(20, 2, "Obs", StateObserverController.StateId, new Vector3(10, 0, 0)),
            new(30, 3, "Bob", 2, new Vector3(20, 0, 0)),
            new(40, 4, "Cara", 1, new Vector3(30, 0, 0)),
        };
        var sent = new List<IOutPacket>();
        var events = new List<string>();
        var pos = Vector3.Zero;
        uint now = 500;
        var c = Make(proxies, sent, events, () => now, ref pos);
        c.Enter(10);

        // Next skips observer 20 -> goes to 30
        c.ObserveNext();
        Assert.That(c.TargetId, Is.EqualTo(30));
        Assert.That(sent.Count, Is.EqualTo(1));
        Assert.That(((SpectateMushtopiaRequest)sent[0]).TargetId, Is.EqualTo(30));

        // Throttled within 300 ms
        now = 799;
        c.ObserveNext();
        Assert.That(c.TargetId, Is.EqualTo(30));
        Assert.That(sent.Count, Is.EqualTo(1));

        // After 300 ms -> advances to 40, then wraps to 10
        now = 800;
        c.ObserveNext();
        Assert.That(c.TargetId, Is.EqualTo(40));
        now = 1200;
        c.ObserveNext();
        Assert.That(c.TargetId, Is.EqualTo(10));

        // Previous wraps back to 40
        now = 1600;
        c.ObservePrevious();
        Assert.That(c.TargetId, Is.EqualTo(40));
        Assert.That(c.GetTargetName(), Is.EqualTo("Cara"));
    }

    [Test]
    public void FollowTargetSnapsBeyond1000AndStepsSmoothlyWithin1000()
    {
        var proxies = new List<ObservableProxy>
        {
            new(10, 1, "Alice", 1, new Vector3(600, 0, 0)),
        };
        Vector3 owner = Vector3.Zero;
        var c = new StateObserverController
        {
            NowMs = () => 1000,
            FillProxies = dst => { for (int i = 0; i < proxies.Count; i++) dst.Add(proxies[i]); },
            GetOwnerPosition = () => owner,
            SetOwnerPosition = p => owner = p,
        };
        c.Enter(10);

        // Smooth step: (600 / 60) * 10 = 100 along +X
        c.Tick(ownerBodyVisible: false);
        Assert.That(owner.X, Is.EqualTo(100f).Within(1e-3f));

        // Distance > 1000: snaps directly to target
        proxies[0] = new(10, 1, "Alice", 1, new Vector3(2500, 50, 0));
        c.Tick(ownerBodyVisible: false);
        Assert.That(owner, Is.EqualTo(new Vector3(2500, 50, 0)));
    }

    [Test]
    public void OnKillPlayerSwitchesToKillerOrNearestOnSuicide()
    {
        var proxies = new List<ObservableProxy>
        {
            new(10, 1, "Victim", 1, new Vector3(0, 0, 0)),
            new(20, 2, "Killer", 1, new Vector3(500, 0, 0)),
            new(30, 3, "Near", 1, new Vector3(50, 0, 0)),
        };
        var sent = new List<IOutPacket>();
        var events = new List<string>();
        var pos = Vector3.Zero;
        uint now = 1000;
        var c = Make(proxies, sent, events, () => now, ref pos);
        c.Enter(10);

        // Unrelated kill does nothing
        c.OnKillPlayer("Killer", "Near");
        Assert.That(c.TargetId, Is.EqualTo(10));

        // Observed victim killed by Killer -> switches to Killer (20)
        c.OnKillPlayer("Killer", "Victim");
        Assert.That(c.TargetId, Is.EqualTo(20));

        // Suicide of observed target -> ObserveOther picks nearest non-20 (Victim at 0,0,0)
        now = 2000;
        proxies.RemoveAt(0); // Victim gone, leaving Killer(20) and Near(30)
        c.OnKillPlayer("Killer", "Killer");
        Assert.That(c.TargetId, Is.EqualTo(30));
    }

    [Test]
    public void WarmTickAllocatesZeroBytes()
    {
        var proxies = new List<ObservableProxy>
        {
            new(10, 1, "Alice", 1, new Vector3(120, 0, 0)),
            new(20, 2, "Bob", 1, new Vector3(240, 0, 0)),
        };
        Vector3 owner = Vector3.Zero;
        var c = new StateObserverController
        {
            NowMs = () => 1000,
            FillProxies = dst => { for (int i = 0; i < proxies.Count; i++) dst.Add(proxies[i]); },
            FindLivePcPosition = _ => null,
            GetOwnerPosition = () => owner,
            SetOwnerPosition = p => owner = p,
        };
        c.Enter(10);
        for (int i = 0; i < 8; i++) c.Tick(false);

        long allocated = Ms2Godot.Tests.Alloc.Least(() =>
        {
            for (int i = 0; i < 60; i++) c.Tick(false);
        });
        Assert.That(allocated, Is.EqualTo(0), "StateObserverController.Tick must not allocate per frame");
    }
}
