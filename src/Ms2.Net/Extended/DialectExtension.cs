using System.Buffers.Binary;

namespace Ms2.Net.Packets;

/// <summary>
/// The packets a server of the extended dialect (<see cref="ServerDialect.Extended"/>) sends beyond the stock opcode table: 0xE000-0xE013.
/// The ones with a name here are read; the others drive that server's own cosmetic or convenience features (channel labels, a fishing effect,
/// a message style, the day cycle light, saved dyes, camera framing, a training dummy, a compass, a fishing bar, a party finder region, a
/// channel on name tags, an emote style; 0xE006, 0xE007 and 0xE012 have no handler) and are ignored, as any opcode the
/// profile has no name for.
/// </summary>
public static class DialectExtension
{
    public const ushort First = 0xE000;
    public const ushort Last = 0xE013;
    /// <summary>The fields with extra drops (<see cref="FieldRewardMessage"/>).</summary>
    public const ushort FieldRewardsOp = 0xE004;
    /// <summary>Charges given back to a skill (<see cref="TryReadRefund"/>).</summary>
    public const ushort RechargeRefundOp = 0xE009;

    /// <summary>The wanted board (<see cref="Extended.WantedBoardMessage"/>), both ways.</summary>
    public const ushort WantedBoardOp = Extended.WantedBoardMessage.Op;

    /// <summary>The fight as the server counts it (<see cref="Extended.MeterSnapshot"/>, <see cref="Extended.MeterBreakdown"/>), both ways.</summary>
    public const ushort MeterOp = Extended.MeterSnapshot.Op;

    /// <summary>True for an opcode of the extended range.</summary>
    public static bool IsExtension(ushort opcode) => opcode is >= First and <= Last;

    /// <summary>0xE009: exactly 12 bytes, i32 skill id (not 0), i32 count (0 or more), i32 floor (0 or more); false for any other body,
    /// which is malformed and ignored.</summary>
    public static bool TryReadRefund(ReadOnlySpan<byte> body, out RechargeRefund refund)
    {
        refund = default;
        if (body.Length != RechargeRefund.Size) return false;
        int skill = BinaryPrimitives.ReadInt32LittleEndian(body);
        int count = BinaryPrimitives.ReadInt32LittleEndian(body[4..]);
        int floor = BinaryPrimitives.ReadInt32LittleEndian(body[8..]);
        if (skill == 0 || count < 0 || floor < 0) return false;
        refund = new RechargeRefund(skill, count, floor);
        return true;
    }
}
