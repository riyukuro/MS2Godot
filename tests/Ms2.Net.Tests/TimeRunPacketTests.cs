using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The time run event (TimeRunEventContext::Read @0x1403fe520, gameeventcontext.cpp:895) the time run dialog reads and the three
/// requests it sends (UITimeRunEventDialog vfunc_28 @0x140ee2b30).</summary>
public class TimeRunPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    static void Item(ByteWriter w, int id, int count) { w.WriteInt(id); w.WriteShort(2); w.WriteInt(count); for (int i = 0; i < 4; i++) w.WriteBool(false); }

    [Test] public void TheEventKeepsItsQuestsDaysFinalItemAndSortedRewards() {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(2);                        // kind 0, two events
        w.WriteUnicodeString("TimeRunEvent");
        w.WriteInt(9); w.WriteInt(1); w.WriteInt(300);        // id, value, total distance
        w.WriteInt(2);
        w.WriteInt(50000100); w.WriteInt(100); w.WriteShort(1);
        w.WriteInt(50000101); w.WriteInt(200); w.WriteShort(2);
        Item(w, 20300009, 5);                                 // the final reward
        w.WriteInt(3);                                        // the rewards, not in key order on the wire
        w.WriteInt(300); Item(w, 20300003, 3);
        w.WriteInt(100); Item(w, 20300001, 1);
        w.WriteInt(200); Item(w, 20300002, 2);
        w.WriteUnicodeString("FinishPayback"); w.WriteInt(77);
        var m = GameEventMessage.Read(Reader(w));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Has.Count.EqualTo(2), "the next entry is read after the time run event");
        var e = (TimeRunEvent) m.EventContexts[0];
        Assert.That((e.Id, e.Value, e.TotalDistance), Is.EqualTo((9, 1, 300)));
        Assert.That(e.Quests, Is.EqualTo(new[] { new TimeRunQuest(50000100, 100, 1), new TimeRunQuest(50000101, 200, 2) }));
        Assert.That((e.FinalItem.ItemId, e.FinalItem.Count), Is.EqualTo((20300009, 5)));
        Assert.That(e.Rewards.Select(x => x.Key), Is.EqualTo(new[] { 100, 200, 300 }), "a sorted map by key");
        Assert.That(e.Rewards[1].Item.ItemId, Is.EqualTo(20300002));
        Assert.That(m.EventContexts[1], Is.EqualTo(new FinishPaybackEvent(77)));
    }

    [Test] public void TheNextRewardKeyIsTheFirstKeyAboveTheValueAndZeroAfterTheLast() {
        var e = new TimeRunEvent(1, 0, 300, new TimeRunQuest[0], default, new[] { (100, default(GuildStorageItem)), (200, default(GuildStorageItem)), (300, default(GuildStorageItem)) });
        Assert.That(e.NextRewardKey(0), Is.EqualTo(100));
        Assert.That(e.NextRewardKey(100), Is.EqualTo(200));
        Assert.That(e.NextRewardKey(299), Is.EqualTo(300));
        Assert.That(e.NextRewardKey(300), Is.EqualTo(0));
    }

    [Test] public void TheFinalRewardRequestIsEventRewardMode3AndNothingMore() {
        var w = new ByteWriter(); new TimeRunFinalRewardRequest().Write(w);
        Assert.That(w.Length, Is.EqualTo(1));
        Assert.That(Reader(w).ReadByte(), Is.EqualTo(3));
        Assert.That(new TimeRunFinalRewardRequest().Op, Is.EqualTo(Outbound.EventReward));
    }

    [Test] public void TheDistanceRewardRequestIsEventRewardMode4WithTheKey() {
        var w = new ByteWriter(); new TimeRunRewardRequest(200).Write(w);
        Assert.That(w.Length, Is.EqualTo(5));
        var r = Reader(w);
        Assert.That((r.ReadByte(), r.ReadInt()), Is.EqualTo(((byte) 4, 200)));
        Assert.That(new TimeRunRewardRequest(200).Op, Is.EqualTo(Outbound.EventReward));
    }

    [Test] public void TheQuestRewardRequestIsQuestMode0x1bWithTheQuest() {
        var w = new ByteWriter(); new QuestTimeRunRewardRequest(50000100).Write(w);
        Assert.That(w.Length, Is.EqualTo(5));
        var r = Reader(w);
        Assert.That((r.ReadByte(), r.ReadInt()), Is.EqualTo(((byte) 0x1b, 50000100)));
        Assert.That(new QuestTimeRunRewardRequest(1).Op, Is.EqualTo(Outbound.Quest));
    }
}
