using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// MsgBox (GMS2 0x124; CNetworkService::gms2_OnMsgBox, networkservice.cpp:1358): whether a gift of a founder's or provider pack is
/// taken on this server. Mode 0: i32 id, the pack's name (merets). Mode 2: i32 id, i32 second id, i32 item id, the pack's name.
/// Any other mode is null. KMS2 numbers the packet too (0x122) and reads it nowhere.
/// </summary>
public abstract record GiftAsk {
    public sealed record Merets(int Id, string Pack) : GiftAsk;
    public sealed record Item(int Id, int Second, int ItemId, string Pack) : GiftAsk;

    public static GiftAsk Read(ByteReader r) {
        switch (r.ReadByte()) {
            case 0: { int id = r.ReadInt(); return new Merets(id, r.ReadUnicodeString()); }
            case 2: { int id = r.ReadInt(); int second = r.ReadInt(); int item = r.ReadInt(); return new Item(id, second, item, r.ReadUnicodeString()); }
            default: return null;
        }
    }
}

/// <summary>GMS2 CNetworkService::gms2_OnMeretGiftAnswer (networkservice.cpp:1385): u8 1, i32 id, bool taken.</summary>
public sealed record MeretGiftAnswer(int Id, bool Taken) : IOutPacket {
    public Outbound Op => Outbound.MsgBox;
    public void Write(ByteWriter w) { w.WriteByte(1); w.WriteInt(Id); w.WriteBool(Taken); }
}

/// <summary>GMS2 CNetworkService::gms2_OnItemGiftAnswer (networkservice.cpp:1394): u8 3, i32 id, i32 second id, bool taken.</summary>
public sealed record ItemGiftAnswer(int Id, int Second, bool Taken) : IOutPacket {
    public Outbound Op => Outbound.MsgBox;
    public void Write(ByteWriter w) { w.WriteByte(3); w.WriteInt(Id); w.WriteInt(Second); w.WriteBool(Taken); }
}
