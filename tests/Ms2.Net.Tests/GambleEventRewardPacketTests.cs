using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The gamble dialog's packets (StartGambleDialog's send uitalkcinematic.cpp:1146, UIGambleDialog::vfunc_79) and the item event
/// box's (SendEventReward @0x140e48600, FUN_140e47f10 @0x140e47f10), and the ItemBox game event (ItemBoxEventContext::Read @0x1403fdf70).</summary>
public class GambleEventRewardPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    [Test] public void TheGambleStartIsOneByte() {
        var w = new ByteWriter(); new GambleRequest(0).Write(w);
        Assert.That(w.Length, Is.EqualTo(1));
        Assert.That(Reader(w).ReadByte(), Is.EqualTo(0));
        Assert.That(new GambleRequest(0).Op, Is.EqualTo(Outbound.Gamble));
    }

    [Test] public void TheNumbersFollowTheProfiles() {
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.Gamble), Is.EqualTo(0x60));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Gamble), Is.EqualTo(0x61));
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.Gamble), Is.EqualTo(0x9C));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.Gamble), Is.EqualTo(0x9E));
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.EventReward), Is.EqualTo(0xF7));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.EventReward), Is.EqualTo(0xF9));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.EventReward), Is.EqualTo(0x97));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.EventReward), Is.EqualTo(0x98));
    }

    [Test] public void TheGambleAnswerIsOneByte() {
        var w = new ByteWriter(); w.WriteByte(1);
        var r = Reader(w);
        Assert.That(GambleMessage.Read(r).Result, Is.EqualTo(GambleMessage.Open));
        r.ExpectEnd("gamble");
    }

    [Test] public void TheEventBoxRequestIsMode2() {
        var w = new ByteWriter(); new EventRewardBoxRequest().Write(w);
        Assert.That(w.Length, Is.EqualTo(1));
        Assert.That(Reader(w).ReadByte(), Is.EqualTo(2));
        Assert.That(new EventRewardBoxRequest().Op, Is.EqualTo(Outbound.EventReward));
    }

    [Test] public void TheEventRewardAnswerReadsTheBoolOnlyForResult2() {
        var w = new ByteWriter(); w.WriteByte(2); w.WriteBool(false);
        var r = Reader(w);
        var m = EventRewardMessage.Read(r);
        r.ExpectEnd("eventreward");
        Assert.That((m.Result, m.Ok), Is.EqualTo(((byte)2, false)));
        var w1 = new ByteWriter(); w1.WriteByte(1);
        var r1 = Reader(w1);
        Assert.That(EventRewardMessage.Read(r1).Result, Is.EqualTo(1));
        r1.ExpectEnd("eventreward1");
    }

    static byte[] ItemBoxBody(int id, int field, int box, string title, string desc, string banner, int key) {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(1);
        w.WriteUnicodeString("ItemBox");
        w.WriteInt(id); w.WriteInt(field); w.WriteInt(box);
        w.WriteUnicodeString(title); w.WriteUnicodeString(desc); w.WriteUnicodeString(banner);
        w.WriteInt(key);
        return w.Buffer.AsSpan(0, w.Length).ToArray();
    }

    [Test] public void TheItemBoxEventIsKept() {
        var r = new ByteReader(ItemBoxBody(7, 2000062, 20300001, "t", "d", "img/banner.png", 4));
        var m = GameEventMessage.Read(r);
        r.ExpectEnd("itembox");
        Assert.That(m.ItemBoxEvents.Single(), Is.EqualTo(new ItemBoxEvent(7, 2000062, 20300001, "t", "d", "img/banner.png", 4)));
    }
}
