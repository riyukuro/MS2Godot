using System;
using System.Collections.Generic;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Skills;

/// <summary>
/// Field-unload buff cleanup (WorldService::FUN_141bbc580, worldservice_1.cpp:10019-10075): runs PCBase::vfunc_15
/// (pcbase.cpp:873 -> AdditionalCliList::ClearAll) on every field NPC and remote user while their buff lists are still
/// reachable through <see cref="UpperHpBarController.ShieldOf"/>, before clearing the maps, invoking field-teardown state
/// reset, and calling <see cref="UpperHpBarController.UntrackAll"/> (which also hides UILapenshardShieldBar 0x4f73 per
/// CUIService::FUN_141adad20(0x620001d), uiservice.cpp:896).
/// </summary>
public static class FieldBuffUnload
{
    public static void UnloadField(
        IDictionary<int, AdditionalBuffList> npcBuffs,
        IEnumerable<AdditionalBuffList> userBuffs,
        Action afterClear,
        UpperHpBarController targetBar)
    {
        if (npcBuffs != null)
        {
            foreach (var l in npcBuffs.Values) l?.ClearAll();
            npcBuffs.Clear();
        }
        if (userBuffs != null)
        {
            foreach (var l in userBuffs) l?.ClearAll();
        }
        afterClear?.Invoke();
        targetBar?.UntrackAll();
    }
}
