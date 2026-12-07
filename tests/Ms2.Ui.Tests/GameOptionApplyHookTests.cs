using Maple2.PacketLib.Tools;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[DataFixture]
public sealed class GameOptionApplyHookTests
{
    [Test]
    public void ExpBarAndAdventureBar_SetPointVisible_UpdatesShowPoint()
    {
        var exp = new ExpBarController();
        var adv = new AdventureLevelExpBarController();
        Assert.That(exp.ShowPoint, Is.True);
        Assert.That(adv.ShowPoint, Is.True);

        exp.SetPointVisible(false);
        adv.SetPointVisible(false);
        Assert.That(exp.ShowPoint, Is.False);
        Assert.That(adv.ShowPoint, Is.False);

        exp.SetPointVisible(true);
        adv.SetPointVisible(true);
        Assert.That(exp.ShowPoint, Is.True);
        Assert.That(adv.ShowPoint, Is.True);
    }

    [Test, GameData]
    public void ExpBars_SetPointVisible_TogglesPointClipInLoadedMovie()
    {
        var m = HudTests.Model();
        m.Features.Add(AdventureLevelExpBarController.Feature);

        var exp = new ExpBarController();
        var expHost = HudTests.Load(exp, m);
        var expPoint = expHost.Child("m_point");
        Assert.That(expPoint, Is.Not.Null);
        Assert.That(expHost.Get(expPoint, "visible"), Is.EqualTo(true));
        exp.SetPointVisible(false);
        Assert.That(expHost.Get(expPoint, "visible"), Is.EqualTo(false));
        exp.SetPointVisible(true);
        Assert.That(expHost.Get(expPoint, "visible"), Is.EqualTo(true));

        var adv = new AdventureLevelExpBarController();
        var advHost = HudTests.Load(adv, m);
        var advPoint = advHost.Child("m_point");
        Assert.That(advPoint, Is.Not.Null);
        Assert.That(advHost.Get(advPoint, "visible"), Is.EqualTo(true));
        adv.SetPointVisible(false);
        Assert.That(advHost.Get(advPoint, "visible"), Is.EqualTo(false));
        adv.SetPointVisible(true);
        Assert.That(advHost.Get(advPoint, "visible"), Is.EqualTo(true));
    }

    [Test]
    public void BuddyAutoRejectAndRideOptionRequests_EncodeClientWire()
    {
        var bw = new ByteWriter();
        new BuddyAutoRejectRequest(true).Write(bw);
        var bReader = new ByteReader(bw.ToArray());
        Assert.That(bReader.ReadByte(), Is.EqualTo(20));
        Assert.That(bReader.ReadInt(), Is.EqualTo(1));

        var rw = new ByteWriter();
        new RideOptionRequest(1).Write(rw);
        var rReader = new ByteReader(rw.ToArray());
        Assert.That(rReader.ReadByte(), Is.EqualTo(6));
        Assert.That(rReader.ReadByte(), Is.EqualTo(1));
    }
}
