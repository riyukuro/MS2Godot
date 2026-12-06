using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The bingo event (BingoContext::Read @0x1404069d0): the old code skipped the reward lists and the two marking items. The window's
/// requests are EventReward modes 0x14, 0x16 and 0x17 (uibingoeventdialog.cpp vfunc_65, OnMessage, SendEventRewardMode23) and its state answers
/// are modes 0x14 and 0x15 (vfunc_79 @0x140baf3a0).</summary>
public class BingoPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    static void Item(ByteWriter w, int id, int rank, int count) => new GuildStorageItem(id, rank, count, false, true, false, false).Write(w);

    static ByteWriter Entry() {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(2);
        w.WriteUnicodeString("BingoEvent");
        w.WriteInt(31);
        w.WriteInt(2);
        w.WriteInt(1); Item(w, 20300001, 1, 3);
        w.WriteInt(2); Item(w, 20300002, 2, 1); Item(w, 20300003, 1, 7);
        w.WriteInt(30000001); w.WriteInt(30000002);
        w.WriteUnicodeString("FinishPayback"); w.WriteInt(77);
        return w;
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test] public void TheEventKeepsItsRewardListsAndItemsAndTheNextEntryIsStillRead() {
        var m = GameEventMessage.Read(Reader(Entry()));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Has.Count.EqualTo(2));
        var e = (BingoEvent) m.EventContexts[0];
        Assert.That((e.Id, e.FreeItemId, e.CashItemId), Is.EqualTo((31, 30000001, 30000002)));
        Assert.That(e.Rewards, Has.Count.EqualTo(2));
        Assert.That(e.Rewards[0].Select(i => (i.ItemId, i.Rank, i.Count)), Is.EqualTo(new[] { (20300001, 1, 3) }));
        Assert.That(e.Rewards[1].Select(i => (i.ItemId, i.Rank, i.Count)), Is.EqualTo(new[] { (20300002, 2, 1), (20300003, 1, 7) }));
        Assert.That(m.EventContexts[1], Is.EqualTo(new FinishPaybackEvent(77)));
    }

    [Test] public void TheThreeRequestsAreTheEventRewardModes() {
        Assert.That(Bytes(new BingoOpenRequest()), Is.EqualTo(new byte[] { 0x14 }));
        var w = new ByteWriter(); w.WriteByte(0x16); w.WriteInt(30000001); w.WriteInt(7);
        Assert.That(Bytes(new BingoCheckRequest(30000001, 7)), Is.EqualTo(w.Buffer.AsSpan(0, w.Length).ToArray()));
        Assert.That(Bytes(new BingoRewardRequest(5)), Is.EqualTo(new byte[] { 0x17, 5, 0, 0, 0 }));
        Assert.That(new BingoOpenRequest().Op, Is.EqualTo(Outbound.EventReward));
        Assert.That(new BingoCheckRequest(1, 2).Op, Is.EqualTo(Outbound.EventReward));
        Assert.That(new BingoRewardRequest(0).Op, Is.EqualTo(Outbound.EventReward));
    }

    [Test] public void TheEventRewardOpcodesAreTheClientsOnKmsAndShiftedByOneOnGms2() {
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.EventReward), Is.EqualTo(0x97));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.EventReward), Is.EqualTo(0x98));
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.EventReward), Is.EqualTo(0xF7));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.EventReward), Is.EqualTo(0xF9));
    }

    [Test] public void ModeFourteenCarriesTheStageTheListsAndTodaysNumbers() {
        var w = new ByteWriter(); w.WriteByte(0x14); w.WriteInt(4242);
        w.WriteUnicodeString("3,9,12"); w.WriteUnicodeString("0,1");
        w.WriteInt(2); w.WriteInt(5); w.WriteInt(17);
        var r = Reader(w);
        var m = BingoStateMessage.Read(r);
        Assert.That((m.Mode, m.Stage, m.Checked, m.Received), Is.EqualTo(((byte) 0x14, 4242, "3,9,12", "0,1")));
        Assert.That(m.Called, Is.EqualTo(new[] { 5, 17 }));
        r.ExpectEnd("bingo open");
    }

    [Test] public void ModeFifteenCarriesTheTwoLists() {
        var w = new ByteWriter(); w.WriteByte(0x15);
        w.WriteUnicodeString("3,9"); w.WriteUnicodeString("2");
        var r = Reader(w);
        var m = BingoStateMessage.Read(r);
        Assert.That((m.Mode, m.Checked, m.Received), Is.EqualTo(((byte) 0x15, "3,9", "2")));
        Assert.That(m.Called, Is.Empty);
        r.ExpectEnd("bingo update");
    }

    [Test] public void OtherModesAreNotBingoState() {
        foreach (byte mode in new byte[] { 0, 12, 0x13, 0x17 }) {
            var w = new ByteWriter(); w.WriteByte(mode); w.WriteInt(0);
            Assert.That(BingoStateMessage.Read(Reader(w)), Is.Null, $"mode {mode}");
        }
    }
}
