using System.Collections.Generic;
using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// OnHideAndSeek modes 2, 3, and 4 UI behaviour (scenestategame.cpp:5237-5300, uimainplayerinfo.cpp:1246-1258):
/// UIMainPlayerInfo::SetHideAndSeekSlotMode and SetHideReason(2, ...), and UIArcadeLifeBar positioning and updates.
/// </summary>
[DataFixture]
public class HideAndSeekModeTests
{
    [Test]
    public void MainPlayerInfoHideReasonsAndArcadeMaskComposeCleanly()
    {
        var c = new MainPlayerInfoController();
        Assert.That(c.HideMask, Is.EqualTo(0u));
        Assert.That(c.SlotMode, Is.EqualTo(0));

        // Hider (mode 2 type != 2): SetHideReason(2, false) hides; observer (8) can stack; clearing 2 keeps 8 until 8 clears
        c.SetHideReason(MainPlayerInfoController.ArcadeHideReason, false);
        Assert.That(c.HideMask, Is.EqualTo(MainPlayerInfoController.ArcadeHideReason));
        c.SetHideReason(MainPlayerInfoController.ObserverHideReason, false);
        Assert.That(c.HideMask, Is.EqualTo(MainPlayerInfoController.ArcadeHideReason | MainPlayerInfoController.ObserverHideReason));

        c.SetHideReason(MainPlayerInfoController.ArcadeHideReason, true);
        Assert.That(c.HideMask, Is.EqualTo(MainPlayerInfoController.ObserverHideReason));
        c.SetHideReason(MainPlayerInfoController.ObserverHideReason, true);
        Assert.That(c.HideMask, Is.EqualTo(0u));
    }

    [Test]
    public void SetHideAndSeekSlotModeTransitionsOncePerRealChangeAndInvokesAs3()
    {
        var c = new MainPlayerInfoController();
        // Before load (no host / no m_playerInfo): no-op, SlotMode stays 0
        c.SetHideAndSeekSlotMode(true);
        Assert.That(c.SlotMode, Is.EqualTo(0));

        var rt = new Runtime();
        var player = new Player(rt, new JsonObject { ["movie"] = "test" });
        var host = new UiHost(player, c, new UiModel(GameTables.Empty) { HasLocalPlayer = true });
        var calls = new List<string>();
        var entity = new AsObject(rt.ObjectClass);
        var pi = new AsObject(rt.ObjectClass);
        var slot = new AsObject(rt.ObjectClass);
        rt.SetProperty(pi, Name.Public("onHideAndSeek"),
            new AsPlainFunction(rt, new NativeMethod("onHideAndSeek", (_, a) => { calls.Add($"onHideAndSeek:{Rt.ToBoolean(a[0])}"); return null; })));
        rt.SetProperty(slot, Name.Public("onSlotModeChange"),
            new AsPlainFunction(rt, new NativeMethod("onSlotModeChange", (_, a) => { calls.Add($"onSlotModeChange:{Rt.ToInt32(a[0])}"); return null; })));
        rt.SetProperty(entity, Name.Public("m_playerInfo"), pi);
        rt.SetProperty(entity, Name.Public("m_slot"), slot);
        host.Entity = entity;

        // 0 -> 1 invokes onSlotModeChange(1) then onHideAndSeek(true)
        c.SetHideAndSeekSlotMode(true);
        Assert.That(c.SlotMode, Is.EqualTo(1));
        Assert.That(calls, Is.EqualTo(new[] { "onSlotModeChange:1", "onHideAndSeek:True" }));

        // Duplicate true is a no-op (uimainplayerinfo.cpp:1253)
        c.SetHideAndSeekSlotMode(true);
        Assert.That(c.SlotMode, Is.EqualTo(1));
        Assert.That(calls.Count, Is.EqualTo(2));

        // 1 -> 0 invokes onSlotModeChange(0) then onHideAndSeek(false)
        c.SetHideAndSeekSlotMode(false);
        Assert.That(c.SlotMode, Is.EqualTo(0));
        Assert.That(calls, Is.EqualTo(new[]
        {
            "onSlotModeChange:1", "onHideAndSeek:True",
            "onSlotModeChange:0", "onHideAndSeek:False",
        }));

        // Duplicate false is a no-op
        c.SetHideAndSeekSlotMode(false);
        Assert.That(calls.Count, Is.EqualTo(4));
    }

    [Test, GameData]
    public void SetHideAndSeekSlotModeRunsCleanlyOnMainPlayerInfoMovie()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var src = TestData.Movies(packs);
        var model = new UiModel(GameTables.Shared(packs, "en")) { Keys = new KeyTable(packs, "en"), HasLocalPlayer = true };
        UiFixture.Apply(model);
        var c = new MainPlayerInfoController();
        var (rt, p) = src.Open(c.Movie, x => x.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        var host = new UiHost(p, c, model);
        Assert.That(host.Load(), Is.True, "uimainplayerinfo load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 10; i++) p.Tick();
        rt.Errors.Clear();

        Assert.That(c.SlotMode, Is.EqualTo(0));
        c.SetHideAndSeekSlotMode(true);
        Assert.That(c.SlotMode, Is.EqualTo(1));
        c.SetHideAndSeekSlotMode(true);
        Assert.That(c.SlotMode, Is.EqualTo(1));
        c.SetHideAndSeekSlotMode(false);
        Assert.That(c.SlotMode, Is.EqualTo(0));
        for (int i = 0; i < 5; i++) p.Tick();
        Assert.That(rt.Errors, Is.Empty, "SetHideAndSeekSlotMode AS3 errors: " + string.Join("; ", rt.Errors));
    }

    [Test]
    public void ArcadeLifeBarTracksSeekerAndHiderPositionsAndLifeUpdates()
    {
        int opens = 0;
        var bar = new ArcadeLifeBarController { OpenRequested = () => opens++ };

        // Mode 2 seeker: position (0x122, -50), Start(init, life, max)
        bar.SetPosition(0x122, -50);
        bar.Start(1, 5, 5);
        Assert.That(bar.Pos, Is.EqualTo((290f, -50f)));
        Assert.That((bar.InitValue, bar.Life, bar.MaxLife), Is.EqualTo((1, 5, 5)));
        Assert.That(opens, Is.EqualTo(1));

        // Mode 4 life update
        bar.SetLife(3, 5);
        Assert.That((bar.Life, bar.MaxLife), Is.EqualTo((3, 5)));

        // Mode 2 hider: position (0, -50)
        bar.SetPosition(0, -50);
        bar.Start(2, 3, 3);
        Assert.That(bar.Pos, Is.EqualTo((0f, -50f)));
        Assert.That((bar.InitValue, bar.Life, bar.MaxLife), Is.EqualTo((2, 3, 3)));
    }
}
