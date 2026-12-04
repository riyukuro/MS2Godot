using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The own PC's dot entry as a queued damage record sees it (<see cref="QueuedBuffRemovals"/>): a dot's last tick and the buff's
/// remove read in one go reach the own list first (the remove, at once) and the record later (the field queue's drain); the
/// record still finds the entry the client's packet order gives it.
/// </summary>
public class QueuedBuffRemovalTests
{
    static readonly AdditionalLevelData Dot = new() { Level = 1, DotSoundMaterial = 100, InvokeEffect = "invoke.xml", InvokeEvent = 0, StopEffect = "stop.xml" };

    sealed class Inserts : IBuffMotionEffects
    {
        public readonly List<string> Calls = new();
        public int Keep(string effect, int ownerId, int casterId) => 0;
        public void Insert(string effect, int ownerId, int casterId) => Calls.Add($"{effect} on {ownerId}");
        public void Stop(int id) { }
        public bool OwnerShown(int ownerId) => true;
    }
    static AdditionalLevelData Level(uint id, ushort level) => id == 60016061 ? Dot : null;

    static BuffPacket Add(int key) => new(BuffPacket.Add, 5, key, 5, 0, new BuffState(0, 6000, 60016061, 1, 1, 1), 0);
    static BuffPacket Remove(int key) => new(BuffPacket.Remove, 5, key, 5, 0, null, null);

    [Test]
    public void TheLastTickReadBeforeTheRemoveFindsItsEntry()
    {
        var list = new AdditionalBuffList(Level);
        var removals = new QueuedBuffRemovals();
        list.Apply(Add(2));
        // read: tick (queued), remove (taken by the list now, its queued event after the tick)
        removals.Removed(2, list.Find(2));
        list.Apply(Remove(2));
        Assert.That(list.Find(2), Is.Null, "the list took the remove");
        Assert.That(removals.Find(list, 2)?.LevelData?.DotSoundMaterial, Is.EqualTo(100), "the queued tick before the remove");
        removals.Drained(2);
        Assert.That(removals.Find(list, 2), Is.Null, "a record after the remove");
        Assert.That(removals.Count, Is.Zero);
    }

    [Test]
    public void TheListsEntryComesFirstAndARemoveOfNothingKeepsNothing()
    {
        var list = new AdditionalBuffList(Level);
        var removals = new QueuedBuffRemovals();
        list.Apply(Add(2));
        var old = list.Find(2);
        removals.Removed(2, old);
        list.Apply(Remove(2));
        list.Apply(Add(2));   // added again in the same read
        Assert.That(removals.Find(list, 2), Is.SameAs(list.Find(2)).And.Not.SameAs(old));
        removals.Removed(3, list.Find(3));
        Assert.That(removals.Find(list, 3), Is.Null);
        Assert.That(removals.Find(null, 2), Is.SameAs(old), "no list yet");
    }

    [Test]
    public void TheLastTickReadBeforeTheRemovePlaysItsInvokeEffect()
    {
        var fx = new Inserts();
        var list = new AdditionalBuffList(Level) { Effects = fx };
        var removals = new QueuedBuffRemovals();
        list.Apply(Add(2));
        removals.Removed(2, list.Find(2));
        list.Apply(Remove(2));
        fx.Calls.Clear();
        list.PlayInvokeEffectsByEvent(0);
        Assert.That(fx.Calls, Is.Empty, "the list as it is now has no entry");
        list.PlayInvokeEffectsByEvent(0, removals);
        Assert.That(fx.Calls, Is.EqualTo(new[] { "invoke.xml on 5" }), "the queued tick before the remove");
        fx.Calls.Clear();
        list.PlayInvokeEffectsByEvent(1, removals);
        Assert.That(fx.Calls, Is.Empty, "a hit's event is not the dot's");
        list.Apply(Add(2));   // added again in the same read: the list's entry plays, once
        fx.Calls.Clear();
        list.PlayInvokeEffectsByEvent(0, removals);
        Assert.That(fx.Calls, Is.EqualTo(new[] { "invoke.xml on 5" }));
        list.Apply(Remove(2));
        removals.Drained(2);
        fx.Calls.Clear();
        list.PlayInvokeEffectsByEvent(0, removals);
        Assert.That(fx.Calls, Is.Empty, "a record after the remove");
    }

    [Test]
    public void TheQueuedTicksInvokeEffectPlaysBeforeTheRemovesStopEffect()
    {
        var fx = new Inserts();
        var removals = new QueuedBuffRemovals();
        var list = new AdditionalBuffList(Level) { Effects = fx, QueuedRemovals = removals };
        list.Apply(Add(2));
        fx.Calls.Clear();
        // read: tick (queued), remove (taken by the list now, its queued event after the tick)
        removals.Removed(2, list.Find(2));
        list.Apply(Remove(2));
        Assert.That(list.Find(2), Is.Null, "the list took the remove");
        Assert.That(fx.Calls, Is.Empty, "the stop effect waits for the remove's queued event");
        list.PlayInvokeEffectsByEvent(0, removals);   // the tick drains
        removals.Drained(2);                          // then the remove
        Assert.That(fx.Calls, Is.EqualTo(new[] { "invoke.xml on 5", "stop.xml on 5" }));
        removals.Drained(2);
        Assert.That(fx.Calls, Has.Count.EqualTo(2), "played once");
    }

    [Test]
    public void TheHeldStopPlaysWhenTheFieldIsLeftBeforeTheRemoveDrains()
    {
        var fx = new Inserts();
        var removals = new QueuedBuffRemovals();
        var list = new AdditionalBuffList(Level) { Effects = fx, QueuedRemovals = removals };
        list.Apply(Add(2));
        fx.Calls.Clear();
        removals.Removed(2, list.Find(2));
        list.Apply(Remove(2));
        Assert.That(fx.Calls, Is.Empty, "held for the queued remove");
        removals.FieldLeft();   // the field goes with the remove's event unread
        Assert.That(fx.Calls, Is.EqualTo(new[] { "stop.xml on 5" }), "the client played it at the remove");
        Assert.That(removals.Count, Is.Zero);
        removals.FieldLeft();
        Assert.That(fx.Calls, Has.Count.EqualTo(1), "played once");
        list.Apply(Add(2));
        fx.Calls.Clear();
        list.Apply(Remove(2));   // nothing in flight now: the next remove stops at once
        Assert.That(fx.Calls, Is.EqualTo(new[] { "stop.xml on 5" }));
    }

    [Test]
    public void ALaterPacketOfTheKeyComesAfterTheHeldStopAndADrainedRemoveStopsAtOnce()
    {
        var fx = new Inserts();
        var removals = new QueuedBuffRemovals();
        var list = new AdditionalBuffList(Level) { Effects = fx, QueuedRemovals = removals };
        list.Apply(Add(2));
        removals.Removed(2, list.Find(2));
        list.Apply(Remove(2));
        fx.Calls.Clear();
        list.Apply(Add(2));   // added again in the same read: the old remove's stop first
        Assert.That(fx.Calls, Is.EqualTo(new[] { "stop.xml on 5" }));
        removals.Removed(2, list.Find(2));
        list.Apply(Remove(2));
        removals.Drained(2);   // the first remove: the second is still in flight
        Assert.That(fx.Calls, Has.Count.EqualTo(1), "the second remove waits for its own event");
        removals.Drained(2);
        Assert.That(fx.Calls, Is.EqualTo(new[] { "stop.xml on 5", "stop.xml on 5" }));
        list.Apply(Add(2));
        fx.Calls.Clear();
        list.Apply(Remove(2));   // no remove of the key in flight (its event drained, or none was counted)
        Assert.That(fx.Calls, Is.EqualTo(new[] { "stop.xml on 5" }));
        list.Apply(Add(2));
        removals.Removed(2, list.Find(2));
        list.Apply(Remove(2));
        removals.FieldLeft();
        Assert.That(fx.Calls, Has.Count.EqualTo(2), "a left field plays what it held");
        removals.Drained(2);
        list.Apply(Add(2));
        Assert.That(fx.Calls, Has.Count.EqualTo(2), "and holds nothing after");
    }
}
