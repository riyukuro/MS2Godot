using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The rock paper scissors event (RpsContext::Read @0x1404008c0, commonfiles/gameeventcontext.cpp:1312): the event id, the title, the
/// reward rows (the play count and its items), two more ints and the end time. The old code skipped the body and kept nothing. The window's
/// Microgame sends (UIRpsEventDialog::vfunc_28 and RequestReward, uirpseventdialog.cpp) have their opcode on both protocols.</summary>
public class RpsEventPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    static void Item(ByteWriter w, int id, int rank, int count) => new GuildStorageItem(id, rank, count, false, true, false, false).Write(w);

    static ByteWriter Entry(bool follow = true) {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(follow ? 2 : 1);
        w.WriteUnicodeString("Rps");
        w.WriteInt(31); w.WriteUnicodeString("rps title");
        w.WriteInt(2);
        w.WriteInt(3); w.WriteInt(2); Item(w, 20000004, 1, 5); Item(w, 20000005, 2, 1);
        w.WriteInt(10); w.WriteInt(1); Item(w, 20000006, 3, 7);
        w.WriteInt(9); w.WriteInt(1234); w.WriteLong(1_800_000_000L);
        if (follow) { w.WriteUnicodeString("FinishPayback"); w.WriteInt(77); }
        return w;
    }

    [Test] public void TheEventKeepsItsRewardRowsKeyAndEndTimeAndTheNextEntryIsStillRead() {
        var m = GameEventMessage.Read(Reader(Entry()));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Has.Count.EqualTo(2));
        var e = (RpsEvent) m.EventContexts[0];
        Assert.That((e.Id, e.Title, e.UnreadValue, e.Key, e.EndTime), Is.EqualTo((31, "rps title", 9, 1234, 1_800_000_000L)));
        Assert.That(e.Rewards, Has.Count.EqualTo(2));
        Assert.That(e.Rewards[0].Count, Is.EqualTo(3));
        Assert.That(e.Rewards[0].Items.Select(i => (i.ItemId, i.Rank, i.Count)), Is.EqualTo(new[] { (20000004, 1, 5), (20000005, 2, 1) }));
        Assert.That((e.Rewards[1].Count, e.Rewards[1].Items[0].ItemId), Is.EqualTo((10, 20000006)));
        Assert.That(m.EventContexts[1], Is.EqualTo(new FinishPaybackEvent(77)));
    }

    [Test] public void TheMicrogameSendsWriteTheModeAndTheRewardIndex() {
        var open = new ByteWriter();
        new RpsOpenBannerRequest().Write(open);
        Assert.That(open.Buffer.AsSpan(0, open.Length).ToArray(), Is.EqualTo(new byte[] { 0, 0 }), "u16 0");
        var reward = new ByteWriter();
        new RpsRewardRequest(5).Write(reward);
        Assert.That(reward.Buffer.AsSpan(0, reward.Length).ToArray(), Is.EqualTo(new byte[] { 10, 0, 5, 0, 0, 0 }), "u16 10, i32 index");
        Assert.That(new RpsOpenBannerRequest().Op, Is.EqualTo(Outbound.Microgame));
        Assert.That(new RpsRewardRequest(1).Op, Is.EqualTo(Outbound.Microgame));
    }

    [Test] public void TheMicrogameOpcodeIsTheClientsOnKmsAndShiftedByOneOnGms2() {
        // opcodes.h:471 SendOp::Microgame 0xA8; opcodes-kms2.tsv: GMS2 0xA9
        Assert.That((ushort) Outbound.Microgame, Is.EqualTo(0xA8));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Microgame), Is.EqualTo(0xA9));
    }
}
