using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound AdventureProtect (KMS RecvOp 0x131; no GMS2 handler — the GMS2 CSceneStateGame switch @0x140c0814f ends at
/// 0x131 WaterGunSkill): CSceneStateGame::FUN_14173f7c0 (@0x14173f7c0, scenestategame.cpp:5371-5376) reads a single u8
/// account state into DAT_143ab2943 (7 = verified; checked with feature 0x111 in uiblackmarketpagemeso.cpp:180 and
/// uicashshopdialog.cpp:1137).
/// </summary>
public readonly record struct AdventureProtectPacket(byte State)
{
    public const byte VerifiedState = 7;

    public static AdventureProtectPacket Read(ByteReader r)
    {
        byte state = r.ReadByte();
        r.ExpectEnd("AdventureProtect");
        return new AdventureProtectPacket(state);
    }
}
