// Inbound 0x8D Rank (GMS2 0x8F): CRankViewer::OnPacket (commonfiles/rankugcmarketbuy.cpp, @0x140769780).
using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>CRankUgcMarketBuy::Read (@0x1407688c0 area, rankugcmarketbuy.cpp:79): i64 id, unicode name, unicode text, u8 flag, i64 value,
/// i32 count.</summary>
public sealed record RankEntry(long Id, string Name, string Text, byte Flag, long Value, int Count)
{
    public static RankEntry Read(ByteReader r) =>
        new(r.ReadLong(), r.ReadUnicodeString(), r.ReadUnicodeString(), r.ReadByte(), r.ReadLong(), r.ReadInt());
}

/// <summary>
/// Inbound Rank (CRankViewer::OnPacket): u8 kind; kind 0 calls ReadList (@0x1407695c0) twice, each u8 list (0 or 1; any other
/// value ends that call before its count, and the second call still reads its own list byte) and i32 count entries that replace
/// that list. Other kinds read nothing more. The client keeps the two lists (GetKind0List / GetKind1List) and nothing reads them in this build.
/// </summary>
public sealed record RankLists(byte Kind, IReadOnlyList<RankEntry> List0, IReadOnlyList<RankEntry> List1, bool Has0, bool Has1)
{
    public static RankLists Read(ByteReader r)
    {
        byte kind = r.ReadByte();
        if (kind != 0) return new RankLists(kind, Array.Empty<RankEntry>(), Array.Empty<RankEntry>(), false, false);
        List<RankEntry> l0 = null, l1 = null;
        for (int n = 0; n < 2; n++)
        {
            byte list = r.ReadByte();
            if (list > 1) continue;   // ReadList returns before the count; OnPacket still makes its second call
            var entries = new List<RankEntry>();
            int count = r.ReadInt();
            for (int i = 0; i < count; i++) entries.Add(RankEntry.Read(r));
            if (list == 0) l0 = entries; else l1 = entries;
        }
        return new RankLists(kind, (IReadOnlyList<RankEntry>)l0 ?? Array.Empty<RankEntry>(), (IReadOnlyList<RankEntry>)l1 ?? Array.Empty<RankEntry>(),
            l0 != null, l1 != null);
    }
}
