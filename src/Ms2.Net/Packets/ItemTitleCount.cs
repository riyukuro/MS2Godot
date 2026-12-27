using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// ItemTitleCount (GMS2 0x61 only; CSceneStateGame::OnItemTitleCount, scenestategame.cpp:6756): i64 the item's uid, i32 its new title
/// count, then the item's options (CItemOption::Deserialize). The client reads the options only for an item it has.
/// </summary>
public sealed record ItemTitleCountMessage(long ItemUid, int Count, ItemOptions Options) {
    public static ItemTitleCountMessage Read(ByteReader r) {
        long uid = r.ReadLong(); int count = r.ReadInt();
        return new(uid, count, ItemReader.ReadGms2Options(r));
    }
}
