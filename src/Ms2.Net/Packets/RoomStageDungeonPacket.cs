using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound RoomStageDungeon (KMS 0xFF, GMS2 0x101; CNetworkService::OnRoomStageDungeon @0x14153e180, networkservice.cpp:1082): u8 kind.
/// Kind 0 reads i32 room id, u8 stage, bool flag and creates the player's stage (CMyCharacter::CreateStage @0x140d9f400); kind 1 reads nothing
/// more and clears it (ClearStage @0x140d9f4b0). Any other kind does nothing, and the client does not look at bytes left in the body.
/// The GMS2 opcode (0x101, and 0x102 for DungeonMission) is the upstream server's SendOp. The GMS2 client's handler reads one more i32 after
/// each kind: kind 0 reads i32 room, u8 stage, bool flag, then an i32 (0x140b5fe71) it hands to 0x14073e460 before the create
/// (0x14073e470); kind 1 reads only that i32 (0x140b5fe1a) before the clear (0x14073e530). It is read here and not used: the setter stores it
/// in a field of CMyCharacter (+0x28) the KMS client does not have, the clear sets that field to 0 again, and it is 0 in every recorded
/// packet (40 of kind 0, 28 of kind 1). The upstream packet's set form (u8 0, i32 room, i32, i16) reads as room, stage 0, flag false and 0.
/// </summary>
public sealed record RoomStageDungeonPacket(bool Create, int RoomId, byte Stage, bool Flag) {
    /// <summary>The packet, null for a kind the client ignores.</summary>
    public static RoomStageDungeonPacket Read(ByteReader r, ProtocolProfile profile) {
        RoomStageDungeonPacket packet;
        switch (r.ReadByte()) {
            case 0: { int room = r.ReadInt(); byte stage = r.ReadByte(); bool flag = r.ReadBool(); packet = new(true, room, stage, flag); break; }
            case 1: packet = new(false, 0, 0, false); break;
            default: return null;
        }
        if (profile.IsGms2 && r.Available >= sizeof(int)) r.ReadInt();   // a server that leaves it out loses nothing
        return packet;
    }
}
