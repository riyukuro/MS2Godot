using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The merge revert window: UIItemMergeRevertDialog (0x4f3d) as <see cref="ItemMergeRevertDialogController"/>, opened by using an
/// "ItemMergeRevert" scroll and answered by ItemMerge mode 6. Live only. STILL-OPEN: the dock beside the inventory.
/// </summary>
public partial class HudScene
{
    ItemMergeRevertDialogController itemRevert;     // from open until the close
    readonly ScrollStage itemRevertStage = new();   // its view, from open until the unload

    bool ItemRevertOpen => itemRevert != null && !itemRevert.IsClosed;

    /// <summary>ItemMergeRevert (@0x140d21480): already open returns; else the scroll is the dialog's item and it is opened.</summary>
    void OpenItemRevert(Item scroll)
    {
        if (ItemRevertOpen) return;
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) { GD.Print("item merge revert: needs the live session"); return; }
        OpenItemRevertWith(live, new(scroll?.Uid ?? 0, 0, 0));
    }

    void OpenItemRevertWith(Ms2Godot.Net.LiveSession live, ItemMergeRevertDialogController.Held held)
    {
        var tables = hudModel.Tables;
        Item ItemOf(EquipItem e) => e == null ? null : InventoryController.ToItem(e, tables.Items);
        ShowItemRevert(new ItemMergeRevertDialogController
        {
            TakeOver = held,
            Send = p => live.SendItemMerge(p),
            Find = uid => ItemOf(live.Items.Get(uid)),
            BagItems = () => live.Items.All.Where(e => live.Items.TabOf?.Invoke(e.Id) == 0).Select(ItemOf).Where(i => i != null),
            Notice = SystemNoticeText,
            // UIItemMergeRevertDialog (@0x140e4cda0, uiitemmergerevertdialog.cpp:216): ShowSystemNotice(..., 3, 1)
            DoneNotice = text => SystemNoticeText(text, SystemTextController.Info),
            RevertMeso = ItemMergeRevertDialogController.CalcRevertMeso,
            Text = key => tables.Common(key) ?? key,
            ItemName = item => ItemTooltip.FormatName(tables, item),
            ModelOf = tables.ItemModels.Get,
            CursorOverUi = () => As3View.AnyMouseOverUi(GetViewport()),
        }, now => OpenItemRevertWith(live, now));
    }

    /// <summary>Shows the window of <paramref name="c"/>; <paramref name="again"/> opens it once more with what it leaves.</summary>
    void ShowItemRevert(ItemMergeRevertDialogController c, Action<ItemMergeRevertDialogController.Held> again)
    {
        c.OtherInFlight = () => ItemMergeOpen && itemMerge.InFlight;
        c.Closed += WatchBag(c.BagChanged);
        itemRevert = c;
        ShowScroll(itemRevertStage, c, () => c.Unanswered, again);
    }
}
