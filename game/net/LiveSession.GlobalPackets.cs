using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Net;

/// <summary>Packets only the global client reads.</summary>
public partial class LiveSession
{
    /// <summary>MsgBox (GMS2 0x124): the gift question. The KMS client has no case for the packet.</summary>
    void OnGiftAsk(GiftAsk ask) => GiftBox.Show(ask, id => CashTables().ItemName(id) ?? "", Send);

    /// <summary>
    /// CSceneStateGame::OnItemTitleCount (GMS2, scenestategame.cpp:6756): the worn item of the uid (PC::GetEquipByUid) takes the count
    /// and its new options; when the count is complete the notice s_word_item_title_create says so.
    /// </summary>
    void OnItemTitleCount(ItemTitleCountMessage m)
    {
        if (Me.EquipByUid(m.ItemUid) is not { } it) return;
        var tables = CashTables();
        int max = tables.Items.Get(it.Id)?.TitleMaxCount ?? 0;
        Me.SetTitleCount(m, max);
        if (ItemTitle.Complete(max, it.TitleCount)) EmitSystemNotice(ItemTitle.CreatedNotice(tables, it.Id), SystemTextController.Warning);
    }
}
