using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The snowman event (SnowmanContext::Read @0x1403ffc00): the old code kept the title and skipped the snowmen, their limits and
/// reward items. The window's two requests are EventReward modes 12 and 13 (uisnowmaneventdialog.cpp SendEventRewardMode12/13) and the answers
/// (FUN_140e96c50 @0x140e96c50) are item lists like mode 0.</summary>
public class SnowmanPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    static void Item(ByteWriter w, int id, int rank, int count) => new GuildStorageItem(id, rank, count, false, true, false, false).Write(w);

    static ByteWriter Entry() {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(2);
        w.WriteUnicodeString("Snowman");
        w.WriteInt(55); w.WriteInt(9); w.WriteUnicodeString("winter");
        w.WriteShort(2);
        w.WriteInt(10); w.WriteInt(3); w.WriteInt(5);                 // snowflakes, daily, accumulated
        w.WriteShort(2); Item(w, 20300001, 1, 3); Item(w, 20300002, 2, 1);
        w.WriteShort(1); Item(w, 20300003, 1, 7);
        w.WriteInt(20); w.WriteInt(4); w.WriteInt(6);
        w.WriteShort(0);
        w.WriteShort(0);
        w.WriteLong(1_800_000_000L); w.WriteUnicodeString("layout/snow.xml");
        w.WriteUnicodeString("FinishPayback"); w.WriteInt(77);
        return w;
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test] public void TheEventKeepsItsSnowmenLimitsItemsEndAndLayoutAndTheNextEntryIsStillRead() {
        var r = Reader(Entry());
        var m = GameEventMessage.Read(r);
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.EventContexts, Has.Count.EqualTo(2));
        var e = (SnowmanEvent) m.EventContexts[0];
        Assert.That((e.Id, e.EventId, e.Title, e.EndTime, e.Layout), Is.EqualTo((55, 9, "winter", 1_800_000_000L, "layout/snow.xml")));
        Assert.That(e.Snowmen.Select(s => (s.MaxSnowflake, s.MaxDaily, s.MaxAccum)), Is.EqualTo(new[] { (10, 3, 5), (20, 4, 6) }));
        Assert.That(e.Snowmen[0].Items.Select(i => (i.ItemId, i.Rank, i.Count)), Is.EqualTo(new[] { (20300001, 1, 3), (20300002, 2, 1) }));
        Assert.That(e.Snowmen[0].BonusItems.Select(i => (i.ItemId, i.Rank, i.Count)), Is.EqualTo(new[] { (20300003, 1, 7) }));
        Assert.That(e.Snowmen[1].Items, Is.Empty);
        Assert.That(m.EventContexts[1], Is.EqualTo(new FinishPaybackEvent(77)));
    }

    [Test] public void TheTwoRequestsAreTheEventRewardModesTwelveAndThirteen() {
        Assert.That(Bytes(new SnowmanDailyRewardRequest(3)), Is.EqualTo(new byte[] { 12, 3 }));
        Assert.That(Bytes(new SnowmanAccumRewardRequest(1)), Is.EqualTo(new byte[] { 13, 1 }));
        Assert.That(new SnowmanDailyRewardRequest(0).Op, Is.EqualTo(Outbound.EventReward));
        Assert.That(new SnowmanAccumRewardRequest(0).Op, Is.EqualTo(Outbound.EventReward));
    }

    [Test] public void TheEventRewardOpcodeIsTheClientsOnKmsAndShiftedByOneOnGms2() {
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.EventReward), Is.EqualTo(0x97));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.EventReward), Is.EqualTo(0x98));
    }

    [Test] public void TheAnswersListTheirItems() {
        foreach (byte mode in new byte[] { 12, 13 }) {
            var w = new ByteWriter(); w.WriteByte(mode); w.WriteInt(2);
            w.WriteInt(20300001); w.WriteShort(3); w.WriteInt(20300002); w.WriteShort(1);
            var r = Reader(w);
            var g = EventRewardGrant.Read(r);
            Assert.That(g.Mode, Is.EqualTo(mode));
            Assert.That(g.Items, Is.EqualTo(new[] { (20300001, 3), (20300002, 1) }), $"mode {mode}");
            r.ExpectEnd("grant");
        }
    }
}
