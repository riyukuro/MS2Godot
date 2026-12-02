using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// UITalkManager::FUN_141b218b0 (client/ms2/uitalkcinematic.cpp:1879-1910), the check after the dialogs' own on an npc of kind
/// 0x23 (the mirror npc): the cap worn in slot 6 (PC::FUN_141655e10(6): <see cref="WornEquipment.TopUsable"/>) must have a model
/// whose &lt;customize&gt; allows a scale, rotation or translation (ItemModelHead::FUN_1405471d0, itemdatastruct.cpp:1030). Else the
/// talk is refused with a system notice (FUN_141275260(id, 1, 1)): a cap hidden by the transparency gem's slot 0 flag
/// (PCGemEquip::IsSlotHidden(0)) gives <see cref="HiddenByGem"/>, any other worn cap <see cref="NotEditable"/>, no cap
/// <see cref="NoCap"/>. Every other kind passes.
/// </summary>
public static class TalkCapCheck
{
    /// <summary>The npc kind the check is for (CNpc::GetKind, not the type).</summary>
    public const int MirrorKind = 0x23;

    /// <summary>The client's common string ids (s_mirror_err_not_editable_cp, ..._by_transp_badge, s_mirror_err_not_equip_cp).</summary>
    public const int NotEditable = 0x82, HiddenByGem = 0x83, NoCap = 0x84;

    /// <summary>The refusal notice's common string id for the npc's kind and the worn cap; 0 when the talk goes on.
    /// <paramref name="cap"/> is the slot 6 item (null: none worn), <paramref name="models"/> the item models, and
    /// <paramref name="slotHidden"/> the worn transparency gem's flag for slot 0.</summary>
    public static int Notice(int npcKind, Item cap, ItemModelTable models, bool slotHidden)
    {
        if (npcKind != MirrorKind) return 0;
        if (cap == null) return NoCap;
        if (cap.Data != null && models?.Get(cap.Data.ItemPreset) is { CapEditable: true }) return 0;
        return slotHidden ? HiddenByGem : NotEditable;
    }
}
