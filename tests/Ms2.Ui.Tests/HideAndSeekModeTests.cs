using System.Collections.Generic;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// OnHideAndSeek modes 2, 3, and 4 UI behaviour (scenestategame.cpp:5237-5300, uimainplayerinfo.cpp:1246-1258):
/// UIMainPlayerInfo::SetHideAndSeekSlotMode and SetHideReason(2, ...), and UIArcadeLifeBar positioning and updates.
/// </summary>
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
