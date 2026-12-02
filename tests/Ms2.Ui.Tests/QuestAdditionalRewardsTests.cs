using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The QuestAdditionalReward game events (GameEventManagerCli Add, Remove, Update, Clear) as the rate map CGameRule keeps
/// (gamerule.cpp:2624-2670).</summary>
public class QuestAdditionalRewardsTests
{
    static QuestAdditionalRewardEvent Event(int id, int type, int subtype, uint exp, params (uint, uint)[] items)
    {
        var rates = new uint[8];
        rates[0] = exp;
        rates[1] = exp * 2;
        return new QuestAdditionalRewardEvent(id, type, subtype, rates, items);
    }

    static GameEventMessage Events(byte kind, params QuestAdditionalRewardEvent[] e) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false) { QuestAdditionalRewardEvents = e };

    static GameEventMessage Removed(params int[] ids) =>
        new(2, Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    [Test]
    public void TheRatesAreThoseOfTheEventOfTheQuestsKey()
    {
        var s = new QuestAdditionalRewards();
        Assert.That(s.Rate(11, 2, 0), Is.EqualTo(0u), "no event: no rate");
        s.Apply(Events(0, Event(1, 11, 2, 5000, (20300001u, 9u))));
        Assert.That((s.Rate(11, 2, 0), s.Rate(11, 2, 1), s.Rate(11, 2, 2)), Is.EqualTo((5000u, 10000u, 0u)));
        Assert.That((s.Rate(11, 3, 0), s.Rate(10, 2, 0)), Is.EqualTo((0u, 0u)), "another type or subtype has none");
        Assert.That((s.Rate(11, 2, 8), s.Rate(11, 2, -1)), Is.EqualTo((0u, 0u)), "GetQuestAdditionalRewardRate answers indices 0 to 7");
        Assert.That((s.ItemRate(11, 2, 20300001), s.ItemRate(11, 2, 20300002), s.ItemRate(11, 3, 20300001)), Is.EqualTo((9u, 0u, 0u)));
    }

    [Test]
    public void AnEventIsAddedRemovedUpdatedAndCleared()
    {
        var s = new QuestAdditionalRewards();
        s.Apply(Events(1, Event(1, 11, 0, 100)));
        s.Apply(Events(1, Event(1, 11, 0, 200)));
        Assert.That(s.Rate(11, 0, 0), Is.EqualTo(100u), "an id already held is not added again");
        s.Apply(Events(3, Event(1, 12, 0, 300)));
        Assert.That((s.Rate(11, 0, 0), s.Rate(12, 0, 0)), Is.EqualTo((0u, 300u)), "an update: the old key goes, the new one starts");
        s.Apply(Events(0, Event(2, 12, 0, 400)));
        Assert.That(s.Rate(12, 0, 0), Is.EqualTo(400u), "a second event on the key replaces the context");
        s.Apply(Removed(1, 99));
        Assert.That(s.Rate(12, 0, 0), Is.EqualTo(0u), "vfunc_6 erases the key whichever event set it");
        s.Apply(Events(0, Event(5, 13, 1, 50)));
        s.Clear();
        Assert.That(s.Rate(13, 1, 0), Is.EqualTo(0u));
        s.Apply(Events(0, Event(5, 13, 1, 50)));
        Assert.That(s.Rate(13, 1, 0), Is.EqualTo(50u), "cleared ids start again");
    }
}
