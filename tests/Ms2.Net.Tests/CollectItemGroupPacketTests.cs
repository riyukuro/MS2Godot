using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The collect item group event (CollectItemGroupContext::Read @0x1404058e0, commonfiles/gameeventcontext.cpp:6515): the context id, the
/// event id, the name, the begin and end times, the condition items and the result item. The old code skipped the body and kept nothing. The
/// window's reward request (UICollectItemGroupEventDialog::OnReceive @0x140be8ba0) is EventReward mode 0x13 and the event id.</summary>
public class CollectItemGroupPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    static void Item(ByteWriter w, int id, int rank, int count) => new GuildStorageItem(id, rank, count, false, true, false, false).Write(w);

    static ByteWriter Entry(bool follow = true) {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(follow ? 2 : 1);
        w.WriteUnicodeString("CollectItemGroup");
        w.WriteInt(5); w.WriteInt(40); w.WriteUnicodeString("collect_name");
        w.WriteLong(1_700_000_000L); w.WriteLong(1_800_000_000L);
        w.WriteInt(3); Item(w, 20000004, 1, 5); Item(w, 20000005, 2, 1); Item(w, 20000006, 3, 7);
        Item(w, 30000001, 4, 2);
        if (follow) { w.WriteUnicodeString("FinishPayback"); w.WriteInt(77); }
        return w;
    }

    [Test] public void TheEventKeepsItsConditionsResultAndTimesAndTheNextEntryIsStillRead() {
        var m = GameEventMessage.Read(Reader(Entry()));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Has.Count.EqualTo(2));
        var e = (CollectItemGroupEvent) m.EventContexts[0];
        Assert.That((e.Id, e.EventId, e.Name, e.Begin, e.End), Is.EqualTo((5, 40, "collect_name", 1_700_000_000L, 1_800_000_000L)));
        Assert.That(e.Conditions.Select(i => (i.ItemId, i.Rank, i.Count)), Is.EqualTo(new[] { (20000004, 1, 5), (20000005, 2, 1), (20000006, 3, 7) }));
        Assert.That((e.Result.ItemId, e.Result.Rank, e.Result.Count), Is.EqualTo((30000001, 4, 2)));
        Assert.That(m.EventContexts[1], Is.EqualTo(new FinishPaybackEvent(77)));
    }

    [Test] public void TheRewardRequestIsTheEventRewardModeAndTheEventId() {
        var w = new ByteWriter();
        new CollectItemGroupRewardRequest(40).Write(w);
        Assert.That(w.Buffer.AsSpan(0, w.Length).ToArray(), Is.EqualTo(new byte[] { 0x13, 40, 0, 0, 0 }), "u8 0x13, i32 event id");
        Assert.That(new CollectItemGroupRewardRequest(1).Op, Is.EqualTo(Outbound.EventReward));
    }

    [Test] public void TheEventRewardOpcodeIsTheClientsOnKmsAndShiftedByOneOnGms2() {
        // opcodes.h SendOp::EventReward 0x97; opcodes-kms2.tsv: GMS2 0x98
        Assert.That((ushort) Outbound.EventReward, Is.EqualTo(0x97));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.EventReward), Is.EqualTo(0x98));
    }
}
