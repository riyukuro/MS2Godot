using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CGameRule's UgcMapCommendation slots (gamerule.cpp:1068-1101) as GameEventUgcMapCommendationGM's OnStart and vfunc_6 fill and
/// empty them (gameevent.cpp:3945, :3949); the ranking dialog's home board reads key 1 (uigamerankingdialog.cpp:1117).</summary>
public class UgcMapCommendationEventsTests
{
    static GameEventMessage Msg(byte kind, params UgcMapCommendationEvent[] events) =>
        new(kind, System.Array.Empty<ShutdownInteractObjectEvent>(), System.Array.Empty<int>(), false) { EventContexts = events };

    static GameEventMessage Removed(params int[] ids) =>
        new(2, System.Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    [Test]
    public void AStartedEventFillsItsKeysSlot()
    {
        var u = new UgcMapCommendationEvents();
        Assert.That(u.Get(1), Is.Null);
        u.Apply(Msg(0, new UgcMapCommendationEvent(10, 1, 77, "a"), new UgcMapCommendationEvent(11, 2, 78, "b")));
        Assert.That(u.Get(1)?.Name, Is.EqualTo("a"));
        Assert.That(u.Get(2)?.Account, Is.EqualTo(78));
    }

    /// <summary>SetUgcMapCommendationEvent replaces the key's slot; the older event's end empties it although the newer one set it.</summary>
    [Test]
    public void ALaterEventTakesTheSlotAndAnEndEmptiesIt()
    {
        var u = new UgcMapCommendationEvents();
        u.Apply(Msg(0, new UgcMapCommendationEvent(10, 1, 77, "a")));
        u.Apply(Msg(1, new UgcMapCommendationEvent(12, 1, 79, "c")));
        Assert.That(u.Get(1)?.Id, Is.EqualTo(12));
        u.Apply(Removed(10));
        Assert.That(u.Get(1), Is.Null, "RemoveUgcMapCommendationEvent(m_d0) removes the key");
    }

    [Test]
    public void AReplacementEndsTheOldThenSetsTheNew()
    {
        var u = new UgcMapCommendationEvents();
        u.Apply(Msg(0, new UgcMapCommendationEvent(10, 1, 77, "a")));
        u.Apply(Msg(3, new UgcMapCommendationEvent(10, 1, 80, "d")));
        Assert.That(u.Get(1)?.Name, Is.EqualTo("d"));
        u.Clear();
        Assert.That(u.Get(1), Is.Null);
    }
}
