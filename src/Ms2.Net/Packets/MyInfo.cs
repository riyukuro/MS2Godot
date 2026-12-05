using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound MyInfo (KMS 0xAE, GMS2 0xB0), CSceneStateGame::OnMyInfo @0x14171b380 (scenestategame.cpp:4195): i32 object id
/// and a unicode motto; the client looks the player up by the id and drops the packet without one. For the own player
/// it then reads an i32 result and a unicode message: result 0 sets the motto (PC::SetName, pc.cpp:1997) and the own
/// info window's setTodayMemo (dialog 0x2711, vfunc_99); another result shows the message, or with an empty message
/// common string 0x8b9 of the motto. Another player's motto is set and nothing more is read.
/// </summary>
public sealed record MyInfoNotice(int ObjectId, string Motto, bool Own, int Result, string Message) {
    /// <summary>The refusal's common string (FormatStringId(0x8b9, motto)) when the message is empty.</summary>
    public const int RefusedId = 0x8b9;

    /// <summary>Reads the packet for a receiver whose own object id is <paramref name="selfObjectId"/>.</summary>
    public static MyInfoNotice Read(ByteReader r, int selfObjectId) {
        int id = r.ReadInt();
        string motto = r.ReadUnicodeString();
        if (id != selfObjectId) return new MyInfoNotice(id, motto, false, 0, "");
        int result = r.ReadInt();
        string message = r.ReadUnicodeString();
        r.ExpectEnd("MyInfo");
        return new MyInfoNotice(id, motto, true, result, message);
    }
}

/// <summary>
/// Outbound MyInfo (KMS 0x3D, GMS2 0x3E), UIPCInfoDialog::OnMessage @0x14132e4d0 (uipcinfodialog.cpp:653): the motto box's
/// yes with a motto CBanTextChecker passes: u8 0, then the motto (WriteUnicodeString).
/// </summary>
public sealed record MyInfoMottoRequest(string Motto) : IOutPacket {
    public Outbound Op => Outbound.MyInfo;
    public void Write(ByteWriter w) { w.WriteByte(0); w.WriteUnicodeString(Motto ?? ""); }
}
