using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>
/// Which HP bars an npc gets, from its row. The client has two, and they do not depend on each other:
/// <list type="bullet">
/// <item>The head bar (UIHpBar 0x4e36, one entity over the npc): CNpc::vfunc_80 (@0x14108fe90,
/// unit_14108e1e0_npcactorandvibrate.cpp:693-705) makes the entity only for a row with the environment's hpBar set
/// (NpcDataCli m_bHpBar, npcdatacli.cpp:181, false when absent); no other path makes one for an npc. Property tag 2
/// (always_display_hp_bar) shows it from spawn (CNpc::vfunc_12, UIHpBar::Entity::vfunc_8 uihpbar.cpp:184).</item>
/// <item>The target bar at the top (UIUpperHpBar 0x4e3d): any npc the local player hits (PCBase::vfunc_112), in the slot
/// GetEntity picks (@0x141b4d170, uiupperhpbar.cpp:375-378): accumulated damage for property tag 5, boss for class 4 or 6, elite for class 3
/// or 7, else normal; property tag 4 brings it up at spawn (unit_14108e1e0_npcactorandvibrate.cpp:578-580).</item>
/// </list>
/// So a field boss whose row has no hpBar shows only the top gauge, and a mob with hpBar shows both once hit.
/// </summary>
public static class NpcHpBarRules
{
    /// <summary>CNpc::vfunc_80: the npc has a head bar entity.</summary>
    public static bool HeadBar(NpcRow row) => row != null && row.HpBar;

    /// <summary>CNpc::vfunc_12 / UIHpBar::Entity::vfunc_8: the head bar is shown from spawn (property tag 2), a row with a head bar only.</summary>
    public static bool HeadBarFromSpawn(NpcRow row) => HeadBar(row) && row.AlwaysDisplayHpBar;

    /// <summary>UIUpperHpBar::GetEntity @0x141b4d170 (uiupperhpbar.cpp:375-378) for an npc: 0 accumulated damage (tag 5), 1 boss (class 4/6),
    /// 2 elite (class 3/7), 3 normal.</summary>
    public static int UpperSlot(int npcClass, bool accumulatedDamage) =>
        accumulatedDamage ? 0 : npcClass switch { 4 or 6 => 1, 3 or 7 => 2, _ => 3 };

    /// <summary>The replay's stand-in head bar (a quad over the npc where no uihpbar layer runs): only in place of the head bar the
    /// client would make, so only without the live bar layer and only for a row with hpBar. The live field never gets one.</summary>
    public static bool StandInBar(bool liveBarLayer, NpcRow row) => !liveBarLayer && HeadBar(row);
}
