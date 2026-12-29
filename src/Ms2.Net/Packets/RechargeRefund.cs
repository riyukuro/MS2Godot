using System.Buffers.Binary;

namespace Ms2.Net.Packets;

/// <summary>
/// Charges given back to a recharge skill: the used count drops by the count, not below the floor (and never below 0); at 0 used the skill's
/// cooldown ends (SkillCooltimes applies it).
/// </summary>
public readonly record struct RechargeRefund(int SkillId, int Count, int Floor)
{
    public const int Size = 12;

    /// <summary>
    /// Inbound SkillRechargeUses (KMS 0x139, CSceneStateGame::FUN_14173fc40 @0x14173fc40, scenestategame.cpp:8959-8963): i32 skill id, i32
    /// floor, i32 count, a floor before the count. The client reads both as unsigned; a negative one is no
    /// count a server means, so it is refused here, as is a body that is too short. Bytes past the three fields are left, as the client leaves them.
    /// </summary>
    public static bool TryReadRechargeUses(ReadOnlySpan<byte> body, out RechargeRefund refund)
    {
        refund = default;
        if (body.Length < Size) return false;
        int skill = BinaryPrimitives.ReadInt32LittleEndian(body);
        int floor = BinaryPrimitives.ReadInt32LittleEndian(body[4..]);
        int count = BinaryPrimitives.ReadInt32LittleEndian(body[8..]);
        if (skill == 0 || count < 0 || floor < 0) return false;
        refund = new RechargeRefund(skill, count, floor);
        return true;
    }

    /// <summary>The used count after the refund: used less the count (at most used), not below the floor.</summary>
    public int UsedAfter(int used) => Math.Max(used - Math.Min(Count, used), Floor);
}
