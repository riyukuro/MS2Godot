using System.Collections.Generic;
using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The packets that carry an item body or a party user record inside another message read it in the profile's
/// layout: on GMS2 the body is the GMS2 one (upstream Item.WriteTo) and the user record has the GMS2 tail.</summary>
public class Gms2ItemBodyCarrierTests {
    static readonly ProtocolProfile Gms = ProtocolProfile.Gms2;

    static ByteReader R(System.Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    static void AssertBody(EquipItem it, ByteReader r, string what) {
        Assert.That((it.CreationTime, it.ExpiryTime, it.RemainUses), Is.EqualTo((111L, 222L, 4)), what);
        Assert.That(r.Available, Is.EqualTo(0), what + " reads the whole body");
    }

    [Test]
    public void TradeItemReadsTheGms2Body() {
        var r = R(w => {
            w.WriteByte(8); w.WriteByte(1); w.WriteInt(20000001); w.WriteLong(0x55); w.WriteInt(1); w.WriteInt(3); w.WriteInt(2); w.WriteInt(0);
            Gms2CharacterListLayoutTests.WriteBody(w);
        });
        var m = TradeMessage.Read(r, Gms);
        AssertBody(m.Item, r, "trade code 8");
    }

    [Test]
    public void ItemLockAppliedReadsTheGms2Body() {
        var held = new EquipItem { Id = 20000001, Uid = 0x55, Rarity = 1 };
        var r = R(w => { w.WriteByte(3); w.WriteByte(1); w.WriteLong(0x55); Gms2CharacterListLayoutTests.WriteBody(w); });
        var m = (ItemLockMessage.Applied) ItemLockMessage.Read(r, uid => uid == 0x55 ? held : null, Gms);
        AssertBody(m.Items[0].Item, r, "item lock mode 3");
    }

    [Test]
    public void ItemUpdateReadsTheGms2Body() {
        var worn = new EquipItem { Id = 20000001, Uid = 0x55, Rarity = 1 };
        var r = R(w => { w.WriteInt(8); w.WriteLong(0x55); Gms2CharacterListLayoutTests.WriteBody(w); });
        var u = ItemUpdate.Read(r, (o, uid) => (true, false, worn), Gms);
        Assert.That(u.Updated, Is.True);
        AssertBody(worn, r, "item update");
    }

    [Test]
    public void ChatAndGroupChatItemLinksReadTheGms2Body() {
        void Link(ByteWriter w) { w.WriteInt(1); w.WriteLong(0x55); w.WriteInt(20000001); w.WriteInt(1); Gms2CharacterListLayoutTests.WriteBody(w); }
        var r = R(Link);
        AssertBody(ChatItemLinks.Read(r, Gms).Items[0], r, "chat item links");
        var g = R(w => { w.WriteByte(0xb); w.WriteInt(2); w.WriteUnicodeString("Ann"); Link(w); });
        var m = (GroupChatItemLinks) GroupChatMessage.Read(g, Gms);
        AssertBody(m.Links.Items[0], g, "group chat mode 0xb");
    }

    [Test]
    public void GroupChatMemberReadsTheGms2UserTail() {
        var user = new PartyUser { AccountId = 105, CharacterId = 5, Name = "Ann", Level = 30, JobGroup = 50, Job = 500, GearScore = 1234, ReturnUserKind = 2, IsSleeping = true };
        var r = R(w => { w.WriteByte(6); w.WriteInt(2); w.WriteUnicodeString("Ann"); w.WriteByte(1); user.Write(w, Gms); });
        var m = (GroupChatMemberAdd) GroupChatMessage.Read(r, Gms);
        Assert.That((m.Member.User.Name, m.Member.User.GearScore, m.Member.User.ReturnUserKind, m.Member.User.IsSleeping), Is.EqualTo(("Ann", 1234, (byte) 2, true)));
        Assert.That(r.Available, Is.EqualTo(0));
    }
}
