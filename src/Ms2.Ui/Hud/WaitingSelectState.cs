using System;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// StateWaitingSelect (client state 0xe, client/ms2/statewaitingselect.cpp:52-238, registered at pc.cpp:680) and the
/// Dye Workshop pose selection (UIItemColoringDialog::PlayDyePose @0x1419ae790, uiitemcoloringdialog.cpp:636-664;
/// FUN_1419af750 @0x1419af750, :820-833; PreviewItem @0x1419b02c0, :978-984; StateIdle equip-change sub-states at
/// stateidle.cpp:424-453, 474-477).
/// <para>
/// Entering state 0xe adds state flag 0x10, zeroes motion, and starts sub 0x4d (Equip_Change_Idle_A, battle stance off,
/// rest face). Selecting a weapon item in the Dye Workshop sets sub 0x55 (battle stance on, weapons held, BATTLE_IDLE);
/// selecting a non-weapon sets sub 0x4d. Periodic PlayDyePose (and dye apply FUN_1419af750) sets one of the one-shot
/// Equip_Change_*_A sub-states (0x4c, 0x4e..0x53), which returns to sub 0x4d on EndOfSequence. Leaving state 0xe
/// removes state flag 0x10 and zeroes motion.
/// </para>
/// <para>STILL-OPEN: sub 0x54 (normal weapon attack skill preview used by UICameraEditDialog, statewaitingselect.cpp:109-125).</para>
/// </summary>
public sealed class WaitingSelectState
{
    public const int StateId = 0xe;
    /// <summary>StateWaitingSelect::vfunc_4 / vfunc_5 (@0x1417ff2e0 / @0x1417ff370, statewaitingselect.cpp:169, 178).</summary>
    public const uint StateFlag = 0x10;

    /// <summary>Sub-states of StateWaitingSelect::vfunc_2 (@0x1417feae0, statewaitingselect.cpp:63-163).</summary>
    public const int
        SubCap = 0x4c,
        SubIdle = 0x4d,
        SubBody = 0x4e,
        SubHead = 0x4f,
        SubHair = 0x50,
        SubGlove = 0x51,
        SubMantle = 0x52,
        SubShoes = 0x53,
        SubWeaponAttack = 0x54,
        SubWeapon = 0x55;

    /// <summary>CommonResource +0x2e0 (commonresource.h:119, uiitemcoloringdialog.cpp:828): dye/hair apply finish effect.</summary>
    public const string CustomizingFinishEffectKey = "customizing_Finish";

    /// <summary>Result of entering or switching a sub-state of StateWaitingSelect.</summary>
    public readonly record struct SubResult(bool Changed, int Sub, string AnimName, bool BattleStance, bool RestFace, bool RestartIfSame);

    public bool Active { get; private set; }
    /// <summary>Current sub-state m_n10 (0 when inactive).</summary>
    public int Sub { get; private set; }

    /// <summary>StateWaitingSelect::vfunc_2 (@0x1417feae0, statewaitingselect.cpp:68-162): the Equip_Change_* sequence of a sub-state, or null for 0x55 (BATTLE_IDLE) / unknown.</summary>
    public static string AnimationName(int sub) => sub switch
    {
        SubCap => "Equip_Change_Cap_A",
        SubIdle => "Equip_Change_Idle_A",
        SubBody => "Equip_Change_Body_A",
        SubHead => "Equip_Change_Head_A",
        SubHair => "Equip_Change_Hair_A",
        SubGlove => "Equip_Change_Glove_A",
        SubMantle => "Equip_Change_Mantle_A",
        SubShoes => "Equip_Change_Shoes_A",
        _ => null,
    };

    /// <summary>StateWaitingSelect::EndOfSequence (@0x1417ff470, statewaitingselect.cpp:191-208): one-shot equip-change subs that return to 0x4d on completion.</summary>
    public static bool ReturnsToIdleOnEnd(int sub) =>
        sub is SubCap or SubBody or SubHead or SubHair or SubGlove or SubMantle or SubShoes;

    /// <summary>StateIdle::vfunc_9 / EndOfSequence (stateidle.cpp:424-453, 474-477): equip-change subs handled in StateIdle.</summary>
    public static bool IsStateIdleEquipChangeSub(int sub) =>
        sub is SubCap or SubBody or SubGlove or SubMantle or SubShoes;

    /// <summary>StateWaitingSelect::vfunc_15 (@0x1417ff6c0, statewaitingselect.cpp:227-232): only sub 0x55 holds weapons.</summary>
    public static bool AllowsWeapons(int sub) => sub == SubWeapon;

    /// <summary>
    /// UIItemColoringDialog::PlayDyePose (@0x1419ae790, uiitemcoloringdialog.cpp:646-656):
    /// Cap (0xd) -&gt; 0x4c, Gloves (0x10) -&gt; 0x51, Mantle (0x12) -&gt; 0x52, Shoes (0x11) -&gt; 0x53, Type == 2 -&gt; 0x4e; else 0.
    /// </summary>
    public static int DyePoseSub(ItemData data)
    {
        if (data == null) return 0;
        int sub = data.EquipSubtype;
        if (sub == 0xd) return SubCap;
        if (sub == 0x10) return SubGlove;
        if (sub == 0x12) return SubMantle;
        if (sub == 0x11) return SubShoes;
        if (data.Type == 2) return SubBody;
        return 0;
    }

    /// <summary>
    /// UIItemColoringDialog::PreviewItem (@0x1419b02c0, uiitemcoloringdialog.cpp:978-984):
    /// weapon items (CItemData::FUN_14053d2f0, <see cref="WornEquipment.IsWeapon"/>) take sub 0x55; non-weapons take sub 0x4d.
    /// </summary>
    public static int PreviewItemSub(ItemData data, ItemModelTable models) =>
        data != null && WornEquipment.IsWeapon(data, models) ? SubWeapon : SubIdle;

    /// <summary>StateWaitingSelect::vfunc_4 (@0x1417ff2e0, statewaitingselect.cpp:166-172): activates state 0xe and sets sub 0x4d.</summary>
    public SubResult Enter()
    {
        Active = true;
        Sub = 0;
        return SetSub(SubIdle);
    }

    /// <summary>StateWaitingSelect::vfunc_2 (@0x1417feae0, statewaitingselect.cpp:63-163).</summary>
    public SubResult SetSub(int sub, string currentAnim = null)
    {
        if (!Active) return default;
        if (sub == SubIdle)
        {
            Sub = SubIdle;
            return new SubResult(true, SubIdle, "Equip_Change_Idle_A", BattleStance: false, RestFace: true, RestartIfSame: false);
        }
        if (sub == SubWeapon)
        {
            Sub = SubWeapon;
            return new SubResult(true, SubWeapon, null, BattleStance: true, RestFace: false, RestartIfSame: false);
        }
        if (ReturnsToIdleOnEnd(sub))
        {
            if (Sub == sub) return default;
            Sub = sub;
            string anim = AnimationName(sub);
            bool same = string.Equals(currentAnim, anim, StringComparison.OrdinalIgnoreCase);
            return new SubResult(true, sub, anim, BattleStance: false, RestFace: false, RestartIfSame: same);
        }
        return default;
    }

    /// <summary>StateWaitingSelect::EndOfSequence (@0x1417ff470, statewaitingselect.cpp:191-208): one-shot sub returns to 0x4d.</summary>
    public SubResult OnEndOfSequence() =>
        Active && ReturnsToIdleOnEnd(Sub) ? SetSub(SubIdle) : default;

    /// <summary>StateWaitingSelect::vfunc_5 (@0x1417ff370, statewaitingselect.cpp:175-180).</summary>
    public void Exit()
    {
        Active = false;
        Sub = 0;
    }
}
