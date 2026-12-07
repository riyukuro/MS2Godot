using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The dungeon time limits (CGameRule AddEventTimeLimitDungeons @0x140479f30, RemoveEventTimeLimitDungeons @0x14047a0a0,
/// GetEventTimeLimitDungeonRanges @0x14047a1b0), open periods (CGameEventValueDungeonOpenPeriod Add/Remove/GetPeriod) and helper bonus
/// (CGameEventValueDungeonHelperBonus Add/Sub/GetBonus) as the game event list fills them.</summary>
public class DungeonRoomEventValuesTests
{
    static GameEventMessage Events(byte kind, params object[] e) =>
        new(kind, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false) { DungeonRoomEvents = e };

    static GameEventMessage Removed(params int[] ids) =>
        new(2, Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    static DungeonEnterTimeLimitEvent Limit(int id, params (int EventId, uint Room, int Start, int End)[] r) =>
        new(id, r.Select(x => new DungeonEnterTimeLimitRange(x.EventId, x.Room, x.Start, x.End)).ToList());

    [Test]
    public void TimeLimitRangesStayInInsertionOrderUntilTheirEventEnds()
    {
        var v = new DungeonRoomEventValues();
        Assert.That(v.TimeLimitRanges(100), Is.Empty);
        v.Apply(Events(1, Limit(7, (7, 100, 3600, 7200), (7, 101, 0, 60)), Limit(8, (8, 100, 36000, 39600))));
        Assert.That(v.TimeLimitRanges(100), Is.EqualTo(new[] { (3600, 7200), (36000, 39600) }));
        Assert.That(v.TimeLimitRanges(101), Is.EqualTo(new[] { (0, 60) }));
        v.Apply(Removed(7));
        Assert.That(v.TimeLimitRanges(100), Is.EqualTo(new[] { (36000, 39600) }), "vfunc_6 takes back the contexts of its own event id");
        Assert.That(v.TimeLimitRanges(101), Is.Empty);
    }

    [Test]
    public void ATimeLimitContextWithAZeroIdIsSkipped()
    {
        var v = new DungeonRoomEventValues();
        v.Apply(Events(1, Limit(7, (0, 100, 1, 2), (7, 0, 3, 4), (7, 100, 5, 6))));
        Assert.That(v.TimeLimitRanges(100), Is.EqualTo(new[] { (5, 6) }));
        Assert.That(v.TimeLimitRanges(0), Is.Empty);
    }

    [Test]
    public void AnOpenPeriodTagHeldByAnotherEventIsRefusedAndNotTakenBack()
    {
        var v = new DungeonRoomEventValues();
        Assert.That(v.OpenPeriod("tagA"), Is.Null);
        v.Apply(Events(1, new DungeonOpenPeriodEvent(7, "tagA", 1000, 2000)));
        v.Apply(Events(1, new DungeonOpenPeriodEvent(8, "tagA", 3000, 4000)));   // Add refuses: "TagID Duplicated", its tag emptied
        Assert.That(v.OpenPeriod("tagA"), Is.EqualTo(((long)1000, (long)2000)));
        v.Apply(Removed(8));
        Assert.That(v.OpenPeriod("tagA"), Is.EqualTo(((long)1000, (long)2000)), "the refused event removes nothing");
        v.Apply(Removed(7));
        Assert.That(v.OpenPeriod("tagA"), Is.Null);
    }

    [Test]
    public void TheAdventureBonusRateIsTheLargestRunningRate()
    {
        // SetAdventureLevelBonusExpRate / RemoveAdventureLevelBonusExpRate (@0x140476930, @0x1404769a0): Unk_GameRuleRateMap keeps the largest
        var v = new DungeonRoomEventValues();
        Assert.That(v.AdventureLevelBonusExpRate, Is.EqualTo(0));
        v.Apply(Events(1, new AdventureLevelBonusExpRateEvent(7, 500), new AdventureLevelBonusExpRateEvent(8, 900)));
        Assert.That(v.AdventureLevelBonusExpRate, Is.EqualTo(900));
        v.Apply(Events(3, new AdventureLevelBonusExpRateEvent(8, 100)));
        Assert.That(v.AdventureLevelBonusExpRate, Is.EqualTo(500));
        v.Apply(Removed(7));
        Assert.That(v.AdventureLevelBonusExpRate, Is.EqualTo(100));
        v.Clear();
        Assert.That(v.AdventureLevelBonusExpRate, Is.EqualTo(0));
    }

    [Test]
    public void TheHelperBonusIsTheSumOfTheRunningEvents()
    {
        var v = new DungeonRoomEventValues();
        Assert.That(v.HelperBonus, Is.EqualTo(0));
        v.Apply(Events(1, new DungeonHelperBonusEvent(7, 5), new DungeonHelperBonusEvent(8, 3)));
        Assert.That(v.HelperBonus, Is.EqualTo(8));
        v.Apply(Events(3, new DungeonHelperBonusEvent(7, 1)));
        Assert.That(v.HelperBonus, Is.EqualTo(4), "an update: the old event's Sub, then Add");
        v.Apply(Removed(8));
        Assert.That(v.HelperBonus, Is.EqualTo(1));
        v.Clear();
        Assert.That(v.HelperBonus, Is.EqualTo(0));
    }

    static DungeonBonusRewardEvent Bonus(int id, uint room, int group, params uint[] boxes) => new(id, room, group, 0, 0, 0, boxes);

    [Test]
    public void TheEventBoxesAreTheGroupsThenTheRoomsAndLeaveWithTheirEvent()
    {
        var v = new DungeonRoomEventValues();
        Assert.That(v.EventBoxIds(100, 2), Is.Empty);
        v.Apply(Events(1, Bonus(7, 100, 0, 11, 12), Bonus(8, 0, 2, 21), Bonus(9, 100, 2, 31)));
        // FUN_14047b300: the group's contexts first (event 8 and 9: a context with a group joins the group map), then the room's (7 and 9)
        Assert.That(v.EventBoxIds(100, 2), Is.EqualTo(new uint[] { 21, 31, 11, 12, 31 }));
        Assert.That(v.EventBoxIds(101, 2), Is.EqualTo(new uint[] { 21, 31 }), "another room of the group");
        Assert.That(v.EventBoxIds(100, 1), Is.EqualTo(new uint[] { 11, 12, 31 }), "another group: the room's only");
        Assert.That(v.EventBoxIds(100, 0), Is.EqualTo(new uint[] { 11, 12, 31 }), "group 0 is never in the group map");
        v.Apply(Removed(9));
        Assert.That(v.EventBoxIds(100, 2), Is.EqualTo(new uint[] { 21, 11, 12 }));
        v.Clear();
        Assert.That(v.EventBoxIds(100, 2), Is.Empty);
    }
}
