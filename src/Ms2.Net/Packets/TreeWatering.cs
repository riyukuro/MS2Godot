using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// The TreeWatering answer (RecvOp 0x118), CSceneStateGame::OnTreeWatering (@0x14173ce30, scenestategame.cpp:6773-6803): a byte
/// mode, then a byte result. Mode 2 (the watering): result 0 reads two ints and shows system notice 0xd1d with them, 1 shows
/// 0xd1f, 2 shows 0xd20. Mode 3 (the bonus): result 0 reads two ints for 0xd1e, 3 shows 0xd21. Any other mode or result reads
/// nothing more and shows nothing.
/// </summary>
public sealed record TreeWateringMessage(byte Mode, byte Result, int A, int B)
{
    public const byte ModeWater = 2, ModeBonus = 3;

    public static TreeWateringMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        if (mode != ModeWater && mode != ModeBonus) return new TreeWateringMessage(mode, 0, 0, 0);
        byte result = r.ReadByte();
        int a = 0, b = 0;
        if (result == 0) { a = r.ReadInt(); b = r.ReadInt(); }
        return new TreeWateringMessage(mode, result, a, b);
    }

    /// <summary>The common string id the client shows for this answer (0 for none) and whether it is formatted with
    /// <see cref="A"/> and <see cref="B"/> (FormatStringId) rather than shown as it is (BlockFormat).</summary>
    public int NoticeId(out bool formatted)
    {
        formatted = Result == 0;
        return (Mode, Result) switch
        {
            (ModeWater, 0) => 0xd1d,
            (ModeWater, 1) => 0xd1f,
            (ModeWater, 2) => 0xd20,
            (ModeBonus, 0) => 0xd1e,
            (ModeBonus, 3) => 0xd21,
            _ => 0,
        };
    }
}

/// <summary>
/// SendOp TreeWatering (0xaa), StateTreeWatering::vfunc_8 (@0x140ad58a0, unit_140ad5280_statetreewateringcontext.cpp:161-190):
/// once the casting bar finished, one byte: 0 for the watering (state kind 0xa0), 1 for the bonus (kind 0xa1).
/// </summary>
public sealed record TreeWateringRequest(byte Action) : IOutPacket
{
    public const byte Water = 0, Bonus = 1;
    public Outbound Op => Outbound.TreeWatering;
    public void Write(ByteWriter w) => w.WriteByte(Action);
}
