// Inbound 0x84 (KMS) / 0x86 (GMS2) Worldmap: UIWorldMapDialog::vfunc_79 (uiworldmapdialog.cpp:400-421).
// Outbound 0x4A (KMS) / 0x4B (GMS2) RequestWorldmap: SendRequestWorldmapMode0 / Mode1 (uiworldmapdialog.cpp:1140, :1840).
using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>One additional info record (Unk_WmAddtionalRecord::Read, worldmapmanager.cpp:1611): i32 field, i32 ranking (the
/// hot spot's population rank, m_1c.m_0), u16 channel (m_1c.m_4).</summary>
public readonly record struct WorldmapRanking(int FieldId, int Ranking, ushort Channel)
{
    public static WorldmapRanking Read(ByteReader r) => new(r.ReadInt(), r.ReadInt(), (ushort)r.ReadShort());
}

/// <summary>
/// Inbound Worldmap: u8 mode. Mode 0 (OnIconPacket, :884) is WorldMapManager::LoadIconPacket (worldmapmanager.cpp:646-656): the
/// special npcs (<see cref="ReadSpecialNpcs"/>), a u8 that when not 0 gives a second special npc list, a u8 that when 1 gives
/// the additional infos (<see cref="ReadAdditional"/>). Mode 1 (OnAdditionalInfoPacket, :903) is the additional infos alone.
/// Any other mode reads nothing more.
/// </summary>
public sealed record Worldmap(byte Mode, IReadOnlyList<SpecialNpcInfo> Npcs, IReadOnlyList<SpecialNpcInfo> Extra,
                              IReadOnlyList<WorldmapRanking> Additional)
{
    public static Worldmap Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        switch (mode)
        {
            case 0:
            {
                var npcs = ReadSpecialNpcs(r);
                var extra = r.ReadByte() != 0 ? ReadSpecialNpcs(r) : null;
                var additional = r.ReadByte() == 1 ? ReadAdditional(r) : null;
                return new Worldmap(mode, npcs, extra, additional);
            }
            case 1:
                return new Worldmap(mode, null, null, ReadAdditional(r));
            default:
                return new Worldmap(mode, null, null, null);
        }
    }

    /// <summary>LoadSpecialNpcs (worldmapmanager.cpp:660-680): u8 type; only type 1 has an i32 group count, each group an i32
    /// count of SpecialNPCInfo records. The records come back in packet order, the groups joined.</summary>
    public static IReadOnlyList<SpecialNpcInfo> ReadSpecialNpcs(ByteReader r)
    {
        var list = new List<SpecialNpcInfo>();
        if (r.ReadByte() != 1) return list;
        int groups = r.ReadInt();
        for (int g = 0; g < groups; g++)
        {
            int count = r.ReadInt();
            for (int i = 0; i < count; i++) list.Add(SpecialNpcInfo.Read(r));
        }
        return list;
    }

    /// <summary>LoadAddtionalInfos (worldmapmanager.cpp:731-750): u8 type; only type 3 has an i32 count of records.</summary>
    public static IReadOnlyList<WorldmapRanking> ReadAdditional(ByteReader r)
    {
        var list = new List<WorldmapRanking>();
        if (r.ReadByte() != 3) return list;
        int count = r.ReadInt();
        for (int i = 0; i < count; i++) list.Add(WorldmapRanking.Read(r));
        return list;
    }
}

/// <summary>Outbound RequestWorldmap mode 0 (SendRequestWorldmapMode0, :1140): u8 0, u8 the radio mode (m_nMode), i32 the
/// selected world.</summary>
public sealed record RequestWorldmapIcons(int RadioMode, int World) : Wire.IOutPacket
{
    public Outbound Op => Outbound.RequestWorldmap;
    public void Write(ByteWriter w) { w.WriteByte(0); w.WriteByte((byte)RadioMode); w.WriteInt(World); }
}

/// <summary>Outbound RequestWorldmap mode 1 (SendRequestWorldmapMode1, :1840, the hot spot radio mode): u8 1, i32 the world.</summary>
public sealed record RequestWorldmapAdditional(int World) : Wire.IOutPacket
{
    public Outbound Op => Outbound.RequestWorldmap;
    public void Write(ByteWriter w) { w.WriteByte(1); w.WriteInt(World); }
}

/// <summary>Outbound EnterEventField (KMS 0x85, GMS2 0x86): UIEnterEventFieldDialog::OnEnterConfirm (@0x140f40340) sends it with no body
/// when the confirm box answers yes.</summary>
public sealed record EnterEventFieldRequest() : Wire.IOutPacket
{
    public Outbound Op => Outbound.EnterEventField;
    public void Write(ByteWriter w) { }
}

/// <summary>Outbound RequestMoveEventField (KMS 0x54, GMS2 0x55): UIWorldMapDialog::MoveByPortal (uiworldmapdialog.cpp:1510), i32 the field.</summary>
public sealed record RequestMoveEventField(int FieldId) : Wire.IOutPacket
{
    public Outbound Op => Outbound.RequestMoveEventField;
    public void Write(ByteWriter w) { w.WriteInt(FieldId); }
}

/// <summary>Inbound MoveEventField (KMS 0x85, GMS2 0x87): UIWorldMapDialog::vfunc_79 (uiworldmapdialog.cpp:413), one byte: 0 shows the
/// notice 0xa1, 1 the notice 0xa4; any other value shows nothing.</summary>
public sealed record MoveEventField(byte Mode)
{
    public static MoveEventField Read(ByteReader r) => new(r.ReadByte());
}
