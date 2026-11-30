using System;
using System.Collections.Generic;
using Godot;
using Ms2.Net.Packets;

namespace Ms2Godot.Net;

// The pet-taming miss effect of a skill damage packet (PCBase::FUN_141671c20's other arm, pcbase.cpp:3940-3953).
public sealed partial class RemoteLayer
{
    readonly List<int> tamingMisses = new();
    Func<int, int> mainTypeOf;
    string tamingMissEffect;

    /// <summary>One <see cref="Ms2.Ui.Hud.DamageNumbers.TamingMisses"/> effect per type 2 hit of a no-damage main type 0x12 attack,
    /// inserted on the target (SetActor) with NoticeMessage's default object kind.</summary>
    void PlayTamingMisses(SkillDamage d)
    {
        tamingMisses.Clear();
        isObject ??= Tracker.HasObject;
        mainTypeOf ??= id => Ms2.Ui.GameTables.Shared(packs, Ms2Godot.GameOptions.StringLanguage).Skills.GetSkillData((uint)id)?.MainType ?? 0;
        Ms2.Ui.Hud.DamageNumbers.TamingMisses(d, SkillDamage, mainTypeOf, isObject, tamingMisses, RegionSkillOf);
        if (tamingMisses.Count == 0) return;
        tamingMissEffect ??= Ms2.Ui.FeatureElements.Constants(packs).String(Ms2.Ui.Hud.DamageNumbers.TamingMissKey, Ms2.Ui.Hud.DamageNumbers.TamingMissDefault);
        foreach (int id in tamingMisses)
            if (NodeOf(id) is { } node)
                combat.PlayEffectOn(tamingMissEffect, node, Ms2.Ui.Hud.DamageNumbers.TamingMissKind);
    }
}
