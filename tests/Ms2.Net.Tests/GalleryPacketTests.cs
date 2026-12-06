using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The gallery event (GalleryContext::Read @0x1403ff0a0, commonfiles/gameeventcontext.cpp:4831): the id, the card quests, the board
/// reward items, the open limit, the title and the end time; the old code skipped the body and kept nothing. The window's three requests are
/// EventReward modes 7, 8 and 9 (uigalleryeventdialog.cpp SendEventRewardMode7/8/9) and the answers (FUN_140c17200) are modes 7 and 8 with the card
/// index and mode 9 with the reward items.</summary>
public class GalleryPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    static void Item(ByteWriter w, int id, int rank, int count) => new GuildStorageItem(id, rank, count, false, true, false, false).Write(w);

    static ByteWriter Entry() {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(2);
        w.WriteUnicodeString("Gallery");
        w.WriteInt(9);
        w.WriteShort(3); w.WriteInt(10001); w.WriteInt(10002); w.WriteInt(10003);
        w.WriteShort(2); Item(w, 20300001, 1, 3); Item(w, 20300002, 2, 1);
        w.WriteInt(2); w.WriteUnicodeString("gallery_title"); w.WriteLong(1_800_000_000L);
        w.WriteUnicodeString("FinishPayback"); w.WriteInt(77);
        return w;
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test] public void TheEventKeepsItsCardsRewardsLimitTitleAndEndAndTheNextEntryIsStillRead() {
        var r = Reader(Entry());
        var m = GameEventMessage.Read(r);
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Has.Count.EqualTo(2));
        var e = (GalleryEvent) m.EventContexts[0];
        Assert.That((e.Id, e.OpenLimit, e.Title, e.EndTime), Is.EqualTo((9, 2, "gallery_title", 1_800_000_000L)));
        Assert.That(e.Cards, Is.EqualTo(new[] { 10001, 10002, 10003 }));
        Assert.That(e.Items.Select(i => (i.ItemId, i.Rank, i.Count)), Is.EqualTo(new[] { (20300001, 1, 3), (20300002, 2, 1) }));
        Assert.That(m.EventContexts[1], Is.EqualTo(new FinishPaybackEvent(77)));
    }

    [Test] public void TheThreeRequestsAreTheEventRewardModes() {
        Assert.That(Bytes(new GalleryCardOpenRequest(4)), Is.EqualTo(new byte[] { 7, 4 }));
        Assert.That(Bytes(new GalleryQuestRewardRequest(2)), Is.EqualTo(new byte[] { 8, 2 }));
        Assert.That(Bytes(new GalleryBoardRewardRequest()), Is.EqualTo(new byte[] { 9 }));
        Assert.That(new GalleryCardOpenRequest(0).Op, Is.EqualTo(Outbound.EventReward));
        Assert.That(new GalleryQuestRewardRequest(0).Op, Is.EqualTo(Outbound.EventReward));
        Assert.That(new GalleryBoardRewardRequest().Op, Is.EqualTo(Outbound.EventReward));
    }

    [Test] public void TheEventRewardOpcodeIsTheClientsOnKmsAndShiftedByOneOnGms2() {
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.EventReward), Is.EqualTo(0x97));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.EventReward), Is.EqualTo(0x98));
    }

    [Test] public void TheCardAnswersCarryTheIndex() {
        foreach (byte mode in new byte[] { 7, 8 }) {
            var w = new ByteWriter(); w.WriteByte(mode); w.WriteByte(2);
            var r = Reader(w);
            var g = EventRewardGrant.Read(r);
            Assert.That((g.Mode, g.Index), Is.EqualTo((mode, 2)), $"mode {mode}");
            r.ExpectEnd("grant");
        }
    }

    [Test] public void TheBoardAnswerListsItsItems() {
        var w = new ByteWriter(); w.WriteByte(9); w.WriteInt(2);
        w.WriteInt(20300001); w.WriteShort(3); w.WriteInt(20300002); w.WriteShort(1);
        var r = Reader(w);
        var g = EventRewardGrant.Read(r);
        Assert.That(g.Mode, Is.EqualTo(9));
        Assert.That(g.Items, Is.EqualTo(new[] { (20300001, 3), (20300002, 1) }));
        r.ExpectEnd("grant");
    }
}
