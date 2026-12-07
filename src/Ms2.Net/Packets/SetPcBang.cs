// Inbound 0xB5 SetPcBang (GMS2 0xB7): CSceneStateGame::OnSetPcbang (scenestategame.cpp:7952, @0x141733f50).
using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound 0xB5 / GMS2 0xB7 (OnSetPcbang, scenestategame.cpp:7952): updates a field player's PC bang grade
/// (<c>PC::FUN_141658ed0</c>), refreshes the inventory buttons and posts <c>NotifyPcBang</c> for the local player.
/// </summary>
public sealed record SetPcBang(int ObjectId, byte Grade)
{
    public static SetPcBang Read(ByteReader r)
    {
        int id = r.ReadInt();
        byte grade = r.ReadByte();
        r.ExpectEnd("SetPcBang");
        return new SetPcBang(id, grade);
    }
}
