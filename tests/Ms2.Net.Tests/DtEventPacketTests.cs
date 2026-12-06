using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The timed event reward list's event (GameEventDTReward, gameeventdtreward.cpp:82-93, BuildContext @0x14041b6e0): the event id and
/// four texts the client turns into the reward steps, the level to reach and the two flags. The old code skipped the texts and kept nothing.</summary>
public class DtEventPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    static ByteWriter Entry(int id, string rewards, string levels, string flags, string last, bool follow = true) {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(follow ? 2 : 1);
        w.WriteUnicodeString("DTReward");
        w.WriteInt(id);
        w.WriteUnicodeString(rewards); w.WriteUnicodeString(levels); w.WriteUnicodeString(flags); w.WriteUnicodeString(last);
        if (follow) { w.WriteUnicodeString("FinishPayback"); w.WriteInt(77); }
        return w;
    }

    [Test] public void TheEventKeepsItsStepsLevelAndFlagsAndTheNextEntryIsStillRead() {
        var m = GameEventMessage.Read(Reader(Entry(12, "0,3600,0,20000004,2,1,0,0,0;1,7200,0,20000005,1,3,0,0,0", "1,20", "1", "0")));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Has.Count.EqualTo(2));
        var e = (DtRewardEvent) m.EventContexts[0];
        Assert.That((e.Id, e.Shown, e.Level, e.B32, e.B33), Is.EqualTo((12, true, 20, true, false)));
        Assert.That(e.Rewards, Has.Count.EqualTo(2));
        Assert.That((e.Rewards[0].B, e.Rewards[0].D, e.Rewards[0].E, e.Rewards[0].F), Is.EqualTo((3600u, 20000004u, 2u, 1u)));
        Assert.That((e.Rewards[1].A, e.Rewards[1].B, e.Rewards[1].D, e.Rewards[1].F), Is.EqualTo((1u, 7200u, 20000005u, 3u)));
        Assert.That(m.EventContexts[1], Is.EqualTo(new FinishPaybackEvent(77)));
    }

    [Test] public void ARowOfTheWrongFieldCountIsSkippedAndAnEmptyRewardTextKeepsNoEvent() {
        var m = GameEventMessage.Read(Reader(Entry(3, "0,60,0,20000004,1,1,0,0;1,90,0,20000005,4,2,0,0,0;", "", "", "x")));
        Assert.That(m.Truncated, Is.False);
        var e = (DtRewardEvent) m.EventContexts[0];
        Assert.That(e.Rewards, Has.Count.EqualTo(1), "the eight field row is dropped");
        Assert.That(e.Rewards[0].E, Is.EqualTo(4u));
        Assert.That((e.Shown, e.Level, e.B32, e.B33), Is.EqualTo((false, 0, false, false)), "empty level and flag texts");

        var none = GameEventMessage.Read(Reader(Entry(4, "", "1,5", "1", "1")));
        Assert.That(none.Truncated, Is.False);
        Assert.That(none.EventContexts, Has.Count.EqualTo(1), "no rows, no context: only the next entry");
        Assert.That(none.EventContexts[0], Is.EqualTo(new FinishPaybackEvent(77)));
    }

    [Test] public void TheLastTextPicksTheSecondValueList() {
        var m = GameEventMessage.Read(Reader(Entry(5, "0,10,0,1,1,1,0,0,0", "1,1", "0", "true", false)));
        Assert.That(((DtRewardEvent) m.EventContexts[0]).B33, Is.True);
        Assert.That(DtRewardEvent.ParseBool("no"), Is.True, "any of 1 o O t T counts");
        Assert.That(DtRewardEvent.ParseBool("0"), Is.False);
        Assert.That(DtRewardEvent.ParseBool(""), Is.False);
    }
}
