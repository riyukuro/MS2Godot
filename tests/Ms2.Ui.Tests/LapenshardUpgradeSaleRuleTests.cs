using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CGameRule's lapenshard upgrade sale rate (m_f38, GetLapenshardUpgradeSaleRate) as the game event list sets it
/// (GameEventManagerCli Add, Remove, Update and Clear with GameEventSaleLapenshardUpgradeRGB's OnStart and vfunc_6).</summary>
public class LapenshardUpgradeSaleRuleTests
{
    static GameEventMessage Events(byte kind, params LapenshardUpgradeSaleEvent[] e) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false) { LapenshardUpgradeSaleEvents = e };

    static GameEventMessage Removed(params int[] ids) =>
        new(2, Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    [Test]
    public void TheLargestRunningRateHoldsUntilItsEventEnds()
    {
        var r = new LapenshardUpgradeSaleRule();
        Assert.That(r.Rate, Is.EqualTo(0), "no event");
        r.Apply(Events(0, new LapenshardUpgradeSaleEvent(5, 2000), new LapenshardUpgradeSaleEvent(6, 3000)));
        Assert.That(r.Rate, Is.EqualTo(3000), "the largest of the running rates");
        r.Apply(Events(1, new LapenshardUpgradeSaleEvent(5, 5000)));
        Assert.That(r.Rate, Is.EqualTo(3000), "an id already held is not started again");
        r.Apply(Events(1, new LapenshardUpgradeSaleEvent(7, 1000)));
        Assert.That(r.Rate, Is.EqualTo(3000), "a smaller later rate does not replace the largest");
        r.Apply(Removed(99));
        Assert.That(r.Rate, Is.EqualTo(3000), "an id not held: nothing");
        r.Apply(Removed(6));
        Assert.That(r.Rate, Is.EqualTo(2000), "the largest of the rest");
        r.Apply(Events(3, new LapenshardUpgradeSaleEvent(5, 500)));
        Assert.That(r.Rate, Is.EqualTo(1000), "an update replaces the held event's rate");
        r.Apply(Removed(5, 7));
        Assert.That(r.Rate, Is.EqualTo(0), "no event left");
    }

    [Test]
    public void ANewGameSceneEndsEveryEvent()
    {
        var r = new LapenshardUpgradeSaleRule();
        r.Apply(Events(3, new LapenshardUpgradeSaleEvent(8, 4000)));
        Assert.That(r.Rate, Is.EqualTo(4000), "an update of an id not held starts it");
        r.Clear();
        Assert.That(r.Rate, Is.EqualTo(0));
        r.Apply(Events(0, new LapenshardUpgradeSaleEvent(8, 1500)));
        Assert.That(r.Rate, Is.EqualTo(1500), "the id can start again after the clear");
    }
}
