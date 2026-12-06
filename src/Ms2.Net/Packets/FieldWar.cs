// Inbound 0x11F FieldWar (GMS2 0x121): CSceneStateGame::OnFieldWar @0x14173dfd0 (scenestategame.cpp:9102-9125).
// Outbound 0xB6 SidePopup (GMS2 0xB8): UISidePopupTalk::vfunc_28 "onEnterFieldWar" @0x140e87420 (uisidepopuptalk_1.cpp:157-162).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>Inbound FieldWar: u8 mode; only mode 0, the announce, is read (i32 the field war id, i64 the expire time in server
/// unix seconds, the side popup's expire). Other modes are kept by their number only.</summary>
public abstract record FieldWarMessage(byte Mode)
{
    public const byte AnnounceMode = 0;

    public static FieldWarMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        if (mode != AnnounceMode) return new FieldWarOther(mode);
        int id = r.ReadInt();
        long expire = r.ReadLong();
        return new FieldWarAnnounce(id, expire);
    }
}

/// <summary>Mode 0: the field war id (a FieldWarData.xml row) and the expire time in server unix
/// seconds (the client writes it as the popup's expire text; getExpireDuration subtracts the server time).</summary>
public sealed record FieldWarAnnounce(int Id, long Expire) : FieldWarMessage(AnnounceMode);

/// <summary>A mode the client does not read.</summary>
public sealed record FieldWarOther(byte Mode) : FieldWarMessage(Mode);

/// <summary>Outbound SidePopup: u8 mode; the side popup's onEnterFieldWar sends 1, nothing else.</summary>
public sealed record SidePopupRequest(byte Mode) : IOutPacket
{
    public const byte EnterFieldWar = 1;
    public Outbound Op => Outbound.SidePopup;
    public void Write(ByteWriter w) => w.WriteByte(Mode);
}
