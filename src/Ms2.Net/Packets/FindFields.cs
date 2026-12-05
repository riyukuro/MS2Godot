using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound FindFields (KMS 0x81, GMS2 0x83), CSceneStateGame::OnFindFields @0x141731610 (scenestategame.cpp:6497): a
/// CAtlArray&lt;unsigned&gt; (operator&gt;&gt;, commonfiles/gameevent.cpp:509: an unsigned i32 count, then that many u32
/// field ids). A non-empty list adds every id to the visited field set (DAT_143ab3058), the set the world map reads to
/// draw a tile as visited.
/// </summary>
public sealed record FindFields(IReadOnlyList<int> FieldIds) {
    public static FindFields Read(ByteReader r) {
        uint count = r.ReadUInt();
        var ids = new List<int>((int) Math.Min(count, 4096u));
        for (uint i = 0; i < count; i++) ids.Add((int) r.ReadUInt());
        r.ExpectEnd("FindFields");
        return new FindFields(ids);
    }
}
