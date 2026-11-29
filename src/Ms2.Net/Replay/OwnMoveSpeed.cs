using System;

namespace Ms2.Net.Replay;

/// <summary>
/// The own pc's move speed (PC::vfunc_95 @0x14165e4a0, pc.cpp:2589-2595, over PCBase::vfunc_95 @0x141671620,
/// pcbase.cpp:2238-2243): the state's base speed (FUN_141671940, m_unk_190.m_z) times the move-speed rate (PCBase::vfunc_96,
/// pcbase.cpp:2269-2274, <see cref="MoveSpeedRate"/>) times m_f92c (1); while the pc stands on water (FUN_141675ed0: the hit
/// report's entity kind 8, pcbase.cpp:4327-4346) that times 1 + the own CEquipment::GetAbilityRate of special ability 3
/// (CEquipment::FUN_1411e0f00, equipment.cpp:691, through FUN_1411f0e30: in double, plus 1e-6). A ridee is no PC: its own
/// vfunc_95 is PCBase's, with CalcRmsiR of the mount speed it takes from its rider (PCBase::vfunc_120 copies stats 0 to 0x22,
/// pcbase.cpp:3317-3320), and no ability term.
/// The rates read the current stat row (FUN_141670a00, m_unk_1c0[2]); until a stat row is applied both are 1.
/// </summary>
public sealed class OwnMoveSpeed
{
    /// <summary>The special ability FUN_1411e0f00 reads on water.</summary>
    public const int SwimSpeedAbility = 3;

    float pcRate = 1f, rideeRate = 1f;

    /// <summary>The own pc's vfunc_96: CalcMsiR of its current movement speed.</summary>
    public float PcRate => pcRate;
    /// <summary>The own ridee's vfunc_96: CalcRmsiR of its rider's current mount speed.</summary>
    public float RideeRate => rideeRate;

    /// <summary>Takes the current stat row (indexed by stat id, at least <see cref="MoveSpeedRate.StatCount"/> long).</summary>
    public void Apply(long[] current)
    {
        pcRate = MoveSpeedRate.Pc(current[MoveSpeedRate.MovementSpeedStat]);
        rideeRate = MoveSpeedRate.Ridee(current[MoveSpeedRate.MountSpeedStat]);
    }

    /// <summary>The vfunc_96 of the body that moves: the ridee's while mounted, else the pc's.</summary>
    public float Rate(bool mounted) => mounted ? rideeRate : pcRate;

    /// <summary>vfunc_95 of a state's base speed: the mounted ridee's, else the pc's with the ability term on water
    /// (<paramref name="swimAbilityRate"/> = GetAbilityRate(3)).</summary>
    public float Speed(float baseSpeed, bool mounted, bool onWater, float swimAbilityRate)
    {
        float f = baseSpeed * Rate(mounted) * 1f;
        if (!mounted && onWater) f = (float)((double)f * (double)(1.0f + swimAbilityRate) + 0.000001);
        return f;
    }
}
