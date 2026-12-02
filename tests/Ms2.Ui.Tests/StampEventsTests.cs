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

    /// <summary>GetStampEvent's last walk is m_b68's CAtlMap order (bins of key % 17 in order, each bin newest first), not key order:
    /// key 18 (bin 1) comes before key 2 (bin 2); in one bin the later key comes first, a replaced key keeps its place and a key
    /// added again after its removal goes to the head of its bin.</summary>
    [Test]
    public void TheLastWalkGoesInTheAtlMapOrderOfTheKeys()
    {
        var s = new StampEvents();
        s.Apply(M(1, E(1, 2), E(2, 18)));
        Assert.That(s.Get(_ => true)?.Id, Is.EqualTo(2), "key 18 is in bin 1, before key 2's bin 2");
        var t = new StampEvents();
        t.Apply(M(1, E(1, 1), E(2, 35)));
        Assert.That(t.Get(_ => true)?.Id, Is.EqualTo(2), "1 and 35 share bin 1: the later one is its head");
        t.Apply(M(1, E(3, 1)));
        Assert.That(t.Get(_ => true)?.Id, Is.EqualTo(2), "a replaced key keeps its place");
        Assert.That(t.Get(k => k == 1)?.Id, Is.EqualTo(3), "and holds the new context");
        t.Apply(Removed(2));
        t.Apply(M(1, E(4, 35)));
        Assert.That(t.Get(_ => true)?.Id, Is.EqualTo(4));
        t.Apply(Removed(3));
        t.Apply(M(1, E(5, 1)));
        Assert.That(t.Get(_ => true)?.Id, Is.EqualTo(5), "key 1 added again goes to the head of its bin");
    }

    /// <summary>StampEventContext::HasStamp (gameeventcontext.cpp:698): any stamp of the quest, whatever its special flag.</summary>
    [Test]
    public void HasStampIsAnyStampOfTheQuest()
    {
        var e = E(1, 0, (5, false), (6, true));
        Assert.That((StampEvents.HasStamp(e, 5), StampEvents.HasStamp(e, 6), StampEvents.HasStamp(e, 7)), Is.EqualTo((true, true, false)));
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
