using System.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The packets only the global client reads or sends: the gift question and its answers, the title count of an item. Every
/// one is read to its end, and the byte after it is still there.</summary>
public class GlobalOnlyPacketTests {
    const byte End = 0x5A;

    static ByteReader R(System.Action<ByteWriter> f) { var w = new ByteWriter(); f(w); w.WriteByte(End); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }
    static byte[] Body(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static void AtEnd(ByteReader r) => Assert.That((r.Available, r.ReadByte()), Is.EqualTo((1, End)), "read to the end");

    [Test]
    public void TheNumbersAreTheGlobalClients() {
        var g = ProtocolProfile.Gms2; var k = ProtocolProfile.Kms2525;
        Assert.That((g.Number(Inbound.MsgBox), g.Number(Outbound.MsgBox), g.Number(Inbound.ItemTitleCount)), Is.EqualTo(((ushort) 0x124, (ushort) 0xB5, (ushort) 0x61)));
        Assert.That((k.Number(Inbound.MsgBox), k.Number(Outbound.MsgBox)), Is.EqualTo(((ushort) 0x122, (ushort) 0xB3)));
        Assert.That(k.TryInbound(0x61, out var op) && op == Inbound.Buddy, "KMS 0x61 stays the friend list");
    }

    [Test]
    public void TheGiftQuestionIsReadToTheEnd() {
        var r = R(w => { w.WriteByte(0); w.WriteInt(77); w.WriteUnicodeString("Founder"); });
        Assert.That(GiftAsk.Read(r), Is.EqualTo(new GiftAsk.Merets(77, "Founder")));
        AtEnd(r);
        r = R(w => { w.WriteByte(2); w.WriteInt(78); w.WriteInt(-9); w.WriteInt(20000001); w.WriteUnicodeString("Provider"); });
        Assert.That(GiftAsk.Read(r), Is.EqualTo(new GiftAsk.Item(78, -9, 20000001, "Provider")));
        AtEnd(r);
        foreach (byte mode in new byte[] { 1, 3, 9 }) Assert.That(GiftAsk.Read(R(w => w.WriteByte(mode))), Is.Null, $"mode {mode} is not a question");
    }

    [Test]
    public void TheGiftAnswersAreTheGlobalClients() {
        Assert.That(Body(new MeretGiftAnswer(0x01020304, true)), Is.EqualTo(new byte[] { 1, 4, 3, 2, 1, 1 }));
        Assert.That(Body(new MeretGiftAnswer(5, false)), Is.EqualTo(new byte[] { 1, 5, 0, 0, 0, 0 }));
        Assert.That(Body(new ItemGiftAnswer(5, 0x01020304, true)), Is.EqualTo(new byte[] { 3, 5, 0, 0, 0, 4, 3, 2, 1, 1 }));
        Assert.That(new IOutPacket[] { new MeretGiftAnswer(1, true), new ItemGiftAnswer(1, 2, true) }.Select(p => p.Op), Is.All.EqualTo(Outbound.MsgBox));
    }

    /// <summary>u8 flag, then 9 groups: one stat option in group 3, one special option in group 4, a merge id each.</summary>
    static void Options(ByteWriter w) {
        w.WriteByte(1);
        for (int i = 0; i < 9; i++) {
            w.WriteShort((short) (i == 3 ? 1 : 0));
            if (i == 3) { w.WriteShort(0x10); w.WriteInt(25); w.WriteFloat(0.5f); }
            w.WriteShort((short) (i == 4 ? 1 : 0));
            if (i == 4) { w.WriteShort(0x0C); w.WriteFloat(0.25f); w.WriteFloat(3f); }
            w.WriteInt(100 + i);
        }
    }

    [Test]
    public void TheTitleCountIsReadToTheEnd() {
        var r = R(w => { w.WriteLong(0x55); w.WriteInt(12); Options(w); });
        var m = ItemTitleCountMessage.Read(r);
        AtEnd(r);
        Assert.That((m.ItemUid, m.Count, m.Options.TitleActive, m.Options.MergeId), Is.EqualTo((0x55L, 12, true, 104)));
        Assert.That((m.Options.Stat[3][0x10], m.Options.StatRate[3][0x10], m.Options.SpecialRate[4][0x0C], m.Options.Special[4][0x0C]), Is.EqualTo((25, 0.5f, 0.25f, 3)));
        Assert.That(m.Options.MergeIds, Is.EqualTo(Enumerable.Range(100, 9)));
    }

    /// <summary>The original looks the item up among the worn ones only (PC::GetEquipByUid), equips and outfits.</summary>
    [Test]
    public void TheWornItemTakesTheCountUpToItsRowsMaximumAndTheOptions() {
        var me = new MyCharacter { Equips = [new EquipItem { Id = 15000001, Uid = 0x55 }], Outfit2 = [new EquipItem { Id = 11300001, Uid = 0x66 }] };
        int told = 0;
        me.Changed += () => told++;
        var m = ItemTitleCountMessage.Read(R(w => { w.WriteLong(0x55); w.WriteInt(12); Options(w); }));
        Assert.That(me.SetTitleCount(m, 10).TitleCount, Is.EqualTo(10), "not above the maximum");
        Assert.That((me.EquipByUid(0x55).TitleCount, me.EquipByUid(0x55).Options, told), Is.EqualTo((10, m.Options, 1)), "the worn item itself, and its listeners are told");
        Assert.That(me.SetTitleCount(m, 100).TitleCount, Is.EqualTo(12));
        Assert.That(me.SetTitleCount(m, 0).TitleCount, Is.Zero, "a row without a maximum counts nothing");
        Assert.That(me.SetTitleCount(m with { ItemUid = 0x66 }, 100).TitleCount, Is.EqualTo(12), "an outfit too");
        Assert.That((me.SetTitleCount(m with { ItemUid = 1 }, 10), told), Is.EqualTo(((EquipItem) null, 4)), "not worn: nothing changes");
    }

    /// <summary>The achieve packet has the modes 0 to 2 in both clients; nothing is made of another one.</summary>
    [Test]
    public void AnotherAchieveModeIsLeftAlone([Values(3, 4)] int mode) =>
        Assert.That(AchieveMessage.Read(R(w => { w.WriteByte((byte) mode); w.WriteInt(21100001); w.WriteBool(true); })), Is.Null);
}
