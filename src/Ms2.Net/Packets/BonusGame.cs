using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Outbound BonusGame (SendOp 0x43; GMS2 0x44): u8 0 + i32 the game id when the "RouletteDialog" talk command opens
/// (UITalkManager::FUN_141b1eb90, uitalkcinematic.cpp:1133, atoi of the argument); u8 2 the spin
/// (CRouletteCinematicComponent::vfunc_2 @0x141081620, cinematiccomponent.cpp:1215, followed by SendNpcTalkMode2(0)).
/// </summary>
public sealed record BonusGameRequest(byte Command, int GameId = 0) : IOutPacket
{
    public const byte LoadCommand = 0, SpinCommand = 2;
    public Outbound Op => Outbound.BonusGame;
    public void Write(ByteWriter w)
    {
        w.WriteByte(Command);
        if (Command == LoadCommand) w.WriteInt(GameId);
    }
}
