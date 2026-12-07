using Ms2.Ui.Skills;

namespace Ms2.Ui.Hud;

/// <summary>
/// The local PC's PC cafe bonus flags (PC::FUN_141658fa0, +0xff9): AdditionalCliList::OnPCBangEffectAdded (@0x140973f40,
/// additionalcli_2.cpp:1294-1305) clears them and, for the additional effect of the client constant PCBangAdditionalEffectID,
/// sets the exp bit (the constant PCBangAdditionalEffectExp, 1) when the effect's level data holds special ability type 1 and the
/// meso bit (PCBangAdditionalEffectMeso, 2) for type 2; OnPCBangEffectRemoved (@0x140974090) clears them. Read from the own effect
/// list, the flags hold while that effect does.
/// </summary>
public static class PcBangEffect
{
    /// <summary>ClientConstants PCBangAdditionalEffectID (Define default 100000006, unit_1402ab440_constantsblocks.cpp:988).</summary>
    public const uint EffectId = 100000006;

    /// <summary>The special ability types the effect's level data is asked for (HasSA((SAType)1) and (SAType)2).</summary>
    public const int ExpSpecialAbility = 1, MesoSpecialAbility = 2;

    /// <summary>FUN_141658fa0() &amp; PCBangAdditionalEffectExp != 0 for the own effect list (null: no effects, no flag).</summary>
    public static bool HasExpBonus(AdditionalBuffList own) => Has(own, ExpSpecialAbility);

    /// <summary>FUN_141658fa0() &amp; PCBangAdditionalEffectMeso != 0 for the own effect list.</summary>
    public static bool HasMesoBonus(AdditionalBuffList own) => Has(own, MesoSpecialAbility);

    static bool Has(AdditionalBuffList own, int specialAbility)
    {
        if (own == null) return false;
        foreach (var b in own.Buffs)
            if (b.Id == EffectId && b.LevelData?.SpecialAbilities is { } sa && sa.ContainsKey(specialAbility)) return true;
        return false;
    }
}
