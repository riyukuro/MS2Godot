using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Inbound Rank: CRankViewer::OnPacket (rankugcmarketbuy.cpp:258) and ReadList (:222), the entries CRankUgcMarketBuy::Read (:79).</summary>
public class RankPacketTests {
    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    static void Entry(ByteWriter w, long id, string name, string text, byte flag, long value, int count) {
        w.WriteLong(id); w.WriteUnicodeString(name); w.WriteUnicodeString(text); w.WriteByte(flag); w.WriteLong(value); w.WriteInt(count);
    }

    [Test]
    public void RankHasItsOpcodeOnBothProfiles() {
        Assert.That((ushort)Inbound.Rank, Is.EqualTo(0x8D), "commonfiles/opcodes.h:149");
        Assert.That(RcLane.Gms2Inbound(Inbound.Rank), Is.EqualTo(0x8F), "GMS2 Rank follows RecallUser 0x8E");
    }

    [Test]
    public void KindZeroReadsBothLists() {
        var m = RankLists.Read(R(w => {
            w.WriteByte(0);
            w.WriteByte(1); w.WriteInt(2); Entry(w, 5, "a", "t1", 1, 900, 3); Entry(w, 6, "b", "t2", 0, -1, 4);
            w.WriteByte(0); w.WriteInt(0);
        }));
        Assert.That((m.Kind, m.Has0, m.Has1, m.List0.Count, m.List1.Count), Is.EqualTo(((byte)0, true, true, 0, 2)));
        Assert.That(m.List1[0], Is.EqualTo(new RankEntry(5, "a", "t1", 1, 900, 3)));
        Assert.That(m.List1[1], Is.EqualTo(new RankEntry(6, "b", "t2", 0, -1, 4)));
    }

    [Test]
    public void AnUnknownListEndsTheReadBeforeItsCount() {
        var m = RankLists.Read(R(w => { w.WriteByte(0); w.WriteByte(0); w.WriteInt(1); Entry(w, 1, "a", "", 0, 2, 3); w.WriteByte(2); }));
        Assert.That((m.Has0, m.Has1, m.List0.Count), Is.EqualTo((true, false, 1)));
    }

    [Test]
    public void AnUnknownFirstListStillLetsTheSecondCallReadItsList() {
        // OnPacket calls ReadList twice whatever the first call read (rankugcmarketbuy.cpp:258-264).
        var m = RankLists.Read(R(w => { w.WriteByte(0); w.WriteByte(2); w.WriteByte(1); w.WriteInt(1); Entry(w, 7, "c", "", 0, 5, 6); }));
        Assert.That((m.Has0, m.Has1, m.List1.Count), Is.EqualTo((false, true, 1)));
        Assert.That(m.List1[0], Is.EqualTo(new RankEntry(7, "c", "", 0, 5, 6)));
    }

    [Test]
    public void OtherKindsReadNothingMore() {
        var m = RankLists.Read(R(w => w.WriteByte(3)));
        Assert.That((m.Kind, m.Has0, m.Has1), Is.EqualTo(((byte)3, false, false)));
    }
}
