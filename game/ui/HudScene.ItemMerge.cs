using Godot;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The item merge window: UIItemMergeOptionDialog (0x4e68) as <see cref="ItemMergeOptionDialogController"/>, fed by the ItemMerge
/// packets (0x74). Modes 0, 1, 2 and 4 go to the dialog; mode 5 reads the item body into the inventory item of the uid and shows
/// the result (or the error), as CSceneStateGame::OnItemFusion does. Live only. STILL-OPEN: the NPC dialog that opens it (0x4e40,
/// no caller in this HUD), the revert dialog 0x4f3d (mode 6 only refreshes the item), the equipment refresh after a result.
/// </summary>
public partial class HudScene
{
    ItemMergeOptionDialogController itemMerge;   // from open until the close
    MovieDialog itemMergeMovie;                  // the movie, from open until the unload

    bool ItemMergeOpen => itemMerge != null && !itemMerge.IsClosed;

    /// <summary>CUIService::ToggleDialog(0x4e68).</summary>
    void ToggleItemMerge()
    {
        if (ItemMergeOpen) { itemMerge.Close(); return; }
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) { GD.Print("item merge: needs the live session"); return; }
        if (itemMergeMovie != null) { itemMergeMovie.Host.Unload(); itemMergeMovie.QueueFree(); itemMergeMovie = null; }
        var tables = hudModel.Tables;
        EquipItem Raw(long uid) => live.Items.Get(uid) ?? live.Me.Equips?.FirstOrDefault(e => e.Uid == uid);
        Item ItemOf(EquipItem e) => e == null ? null : InventoryController.ToItem(e, tables.Items);
        var c = new ItemMergeOptionDialogController
        {
            Send = p => live.SendItemMerge(p),
            Find = uid => ItemOf(Raw(uid)),                              // FUN_1419be700: inventory or equipped
            FindBag = uid => ItemOf(live.Items.Get(uid)),                // Unk_Inventory::FindItemByUid: the inventory only
            BagItems = () => live.Items.All.Where(e => live.Items.TabOf?.Invoke(e.Id) == 0).Select(ItemOf).Where(i => i != null),
            EquippedItems = () => (live.Me.Equips ?? Array.Empty<EquipItem>()).Select(ItemOf).Where(i => i != null),
            Meso = () => hudModel.HasLocalPlayer ? hudModel.Player.Mesos : 0,
            CountById = id => live.Items.All.Where(e => e.Id == id).Sum(e => e.Amount),
            CountByTag = tag => (int)Ms2.Ui.Shop.ShopController.CountItemsByTag(live.Items.All, tables.Items, tag),
            Notice = SystemNoticeText,
            MissingBox = text => MessageBoxQueue.Show(MessageBoxQueue.Create(0, text, null, "")),
            ChatLine = text => ChatLog.AddSystemLine(text, TalkKind.SystemNotice),
            Text = key => tables.Common(key) ?? key,
            ItemName = id => tables.ItemName(id) ?? "",
            TalkActive = () => live.TalkNpcId != 0,                      // RequestResultTalk: FUN_141b213c0, a talk is open
            TalkNpcId = () => live.TalkNpcDataId,                        // GetTalkNpcId @0x141b212f0: the npc data id
        };
        c.Unloaded += () =>
        {
            itemMergeMovie?.Host.Unload(); itemMergeMovie?.QueueFree(); itemMergeMovie = null;
        };
        itemMerge = c;
        BindBoxAnswers();
        itemMergeMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"item merge: load={itemMergeMovie.Loaded}");
        uiRoot.AddChild(itemMergeMovie);
    }

    Action unwatchItemMerge;

    /// <summary>
    /// CSceneStateGame::OnItemFusion (scenestategame.cpp:5906), for the session: the packets are applied whether or not a dialog is
    /// open. Modes 0, 1, 2 and 4 go to the open merge dialog; mode 5 reads the item body into the inventory or equipped item and
    /// shows the result (or the error); mode 6 reads it into the inventory item and tells the revert dialog.
    /// STILL-OPEN: the equipment refresh (FUN_1411e7660) after a mode 5 on an equipped item.
    /// </summary>
    void WatchItemMerge()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        void On(ItemMergePacket p, Maple2.PacketLib.Tools.ByteReader r)
        {
            var items = hudModel.Tables.Items;
            switch (p.Mode)
            {
                case 5:
                    if (p.Error != 0) { if (ItemMergeOpen) itemMerge.ShowMergeError(p.Error); return; }
                    if ((live.Items.Get(p.Uid) ?? live.Me.Equips?.FirstOrDefault(x => x.Uid == p.Uid)) is { } e)
                    {
                        ItemReader.ReadBodyInto(r, e);
                        if (ItemMergeOpen) itemMerge.ShowMergeResult(InventoryController.ToItem(e, items));
                    }
                    return;
                case 6:
                    if (live.Items.Get(p.Uid) is { } inv)
                    {
                        ItemReader.ReadBodyInto(r, inv);
                        if (ItemRevertOpen) itemRevert.ShowReverted(InventoryController.ToItem(inv, items));
                    }
                    return;
                default:
                    if (ItemMergeOpen) itemMerge.OnPacket(p);
                    return;
            }
        }
        live.ItemMergeReceived += On;
        unwatchItemMerge = () => live.ItemMergeReceived -= On;
    }
    // ---- the scripted live run's hooks ----------------------------------------------------------------------------------

    /// <summary>The window is open with its movie loaded.</summary>
    public bool ItemMergeOpenScripted() => ItemMergeOpen && itemMergeMovie?.Loaded == true;

    /// <summary>The inventory's merge button as the player clicks it (onClickItemMerge, its shutdown and battle checks); with the
    /// inventory closed the window's toggle itself.</summary>
    public void ItemMergeInventoryScripted()
    {
        if (inventory is { IsClosed: false }) inventory.OnCallback("onClickItemMerge", System.Array.Empty<object>());
        else if (!ItemMergeOpen) ToggleItemMerge();
    }

    /// <summary>A movie command as the movie raises it (onMergeItemSelect uid, onMaterialItemSelect uid, onMerge,
    /// onMergeSelectOption bool, onResetDialog).</summary>
    public bool ItemMergeCallScripted(params object[] call)
    {
        if (!ItemMergeOpenScripted()) return false;
        itemMergeMovie.Player.External?.Invoke(itemMergeMovie.Host.Id, call);
        return true;
    }

    /// <summary>The window's state for the run's log: open, the phase, the picked item and material, the mode 1 material uids,
    /// the preview's meso and ingredient count, and whether the picked item holds merged options.</summary>
    public (bool Open, int Phase, long Item, long Material, long[] Materials, long Meso, int Ingredients, bool Merged) ItemMergeStateScripted() =>
        ItemMergeOpen
            ? (true, itemMerge.Phase, itemMerge.ItemUid, itemMerge.MaterialUid, itemMerge.MaterialUids.ToArray(), itemMerge.Proxy.Meso,
                itemMerge.Proxy.Ingredients.Length, ItemMergeOptionDialogController.HasMergedOptions(itemMerge.Find?.Invoke(itemMerge.ItemUid)))
            : default;

    /// <summary>The window closed as its close button closes it.</summary>
    public void ItemMergeCloseScripted() { if (ItemMergeOpen) itemMerge.Close(); }
}
