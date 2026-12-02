using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class StampEventsTests
{
    static StampEventEvent E(int id, int key, params (int Quest, bool Special)[] stamps) =>
        new(id, "t" + id, key, stamps.Select(s => new StampRow(s.Quest, s.Special)).ToList());

    static GameEventMessage M(byte kind, params StampEventEvent[] events) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false) { StampEvents = events };

    static GameEventMessage Removed(params int[] ids) =>
        new(2, Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    [Test]
    public void AnEventIsHeldByItsKeyUntilItsIdIsRemoved()
    {
        var s = new StampEvents();
        Assert.That(s.Get(_ => true), Is.Null);
        s.Apply(M(1, E(1, 0)));
        Assert.That(s.Get(_ => false)?.Id, Is.EqualTo(1));
        s.Apply(Removed(99));
        Assert.That(s.Get(_ => false)?.Id, Is.EqualTo(1), "an id that is not held changes nothing");
        s.Apply(Removed(1));
        Assert.That(s.Get(_ => true), Is.Null);
    }

    [Test]
    public void AHeldIdIsSkippedAndKindThreeReplacesIt()
    {
        var s = new StampEvents();
        s.Apply(M(0, E(1, 0, (5, false))));
        s.Apply(M(1, E(1, 0, (6, false))));
        Assert.That(StampEvents.GetStampFlag(s.Get(_ => false), 5), Is.EqualTo(0), "the held id is not added twice");
        s.Apply(M(3, E(1, 0, (6, true))));
        Assert.That(StampEvents.GetStampFlag(s.Get(_ => false), 5), Is.EqualTo(-1));
        Assert.That(StampEvents.GetStampFlag(s.Get(_ => false), 6), Is.EqualTo(1));
    }

    [Test]
    public void GetStampEventPrefersTheAttendKeysThenKeyZeroThenTheFirstWithItsFlag()
    {
        var s = new StampEvents();
        s.Apply(M(1, E(1, 7), E(2, 10002), E(3, 10001)));
        Assert.That(s.Get(k => k == 10001 || k == 10002)?.Id, Is.EqualTo(3), "10001 first");
        Assert.That(s.Get(k => k == 10002)?.Id, Is.EqualTo(2));
        Assert.That(s.Get(_ => false), Is.Null, "no key 0 and no flag");
        Assert.That(s.Get(k => k == 7)?.Id, Is.EqualTo(1), "the first context whose flag is set");
        s.Apply(M(1, E(4, 0)));
        Assert.That(s.Get(_ => false)?.Id, Is.EqualTo(4), "key 0 needs no flag");
        Assert.That(s.Get(k => k == 10001)?.Id, Is.EqualTo(3), "but the attend key still wins");
    }

    [Test]
    public void ClearDropsEveryEvent()
    {
        var s = new StampEvents();
        s.Apply(M(1, E(1, 0)));
        s.Clear();
        Assert.That(s.Get(_ => true), Is.Null);
        s.Apply(M(1, E(1, 0)));
        Assert.That(s.Get(_ => true)?.Id, Is.EqualTo(1), "a cleared id can be added again");
    }
}
