using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The extraction scroll window UIItemExtractionScrollDialog (0x4f49) as <see cref="ItemExtractionScrollDialogController"/>:
/// the ItemExtraction item use opens it on the scroll (@0x140d21ad0), GlamourAnvil answers the loaded window.
/// </summary>
public partial class HudScene
{
    ItemExtractionScrollDialogController itemExtractionScroll;   // from open until the close
    readonly ScrollStage itemExtractionScrollStage = new();      // its view, from open until the unload
    Action unwatchItemExtractionScroll;

    bool ItemExtractionScrollOpen => itemExtractionScroll != null && !itemExtractionScroll.IsClosed;

    /// <summary>UIItemExtractionScrollDialog::vfunc_79 (@0x140e4a010), the dialog's RecvOp entry: the loaded window only.</summary>
    void WatchItemExtractionScroll()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        void On(ItemExtractionPacket p)
        {
            if (ItemExtractionScrollOpen) itemExtractionScroll.OnPacket(p);
        }
        live.ItemExtractionReceived += On;
        unwatchItemExtractionScroll = () =>
        {
            live.ItemExtractionReceived -= On;
            if (ItemExtractionScrollOpen) itemExtractionScroll.Close();
            itemExtractionScroll = null;
            itemExtractionScrollStage.Drop?.Invoke();
        };
    }

    /// <summary>The use handler's SetScrollUid and FUN_141924680 (the open). Offline the window opens on the bag item with no
    /// sends.</summary>
    void OpenItemExtractionScroll(Item scroll)
    {
        if (scroll == null) return;
        var live = Ms2Godot.Net.LiveSession.Instance;
        OpenItemExtractionScroll(live, uid => live != null ? ScrollItem(live, uid) : uid == scroll.Uid ? scroll : null, new(scroll.Uid));
    }

    void OpenItemExtractionScroll(Ms2Godot.Net.LiveSession live, Func<long, Item> find, ItemScrollController.Held held)
    {
        var c = new ItemExtractionScrollDialogController
        {
            TakeOver = held,
            Send = p => live?.SendItemExtractionScroll(p),
            FindItem = find,
            BagItems = () => live == null ? [] : BagOf(live, Gear),
            // the client edits the shared CItem; here the inventory's record is replaced and redraws
            Store = item => { if (live != null && item?.Record is { } record && live.Items.Get(item.Uid) != null) live.Items.Apply(new ItemMessage.Update(item.Uid, record)); },
        };
        c.NoticeText += (text, log) => SystemNoticeText(text, SystemTextController.Warning, log);
        c.SetScrollUid(held.Scroll);
        ShowItemExtractionScroll(c, now => OpenItemExtractionScroll(live, find, now));
    }

    void ShowItemExtractionScroll(ItemExtractionScrollDialogController c, Action<ItemScrollController.Held> again)
    {
        c.InventoryRefresh += InventoryButtonsAndFlags;
        ShowItemScroll(itemExtractionScrollStage, itemExtractionScroll = c, again);
    }

    // ---- the scripted live run's hooks ----------------------------------------------------------------------------------

    /// <summary>The window is open with its movie loaded.</summary>
    public bool ItemExtractionScrollOpenScripted() => ItemExtractionScrollOpen && itemExtractionScrollStage.Movie?.Loaded == true;

    /// <summary>The bag item <paramref name="uid"/> dropped on the window's slot (FUN_140e4a920).</summary>
    public bool ItemExtractionScrollDropScripted(long uid)
    {
        if (!ItemExtractionScrollOpenScripted()) return false;
        itemExtractionScroll.Drop(uid);
        return true;
    }

    /// <summary>A movie command as the movie raises it (onOk).</summary>
    public bool ItemExtractionScrollCallScripted(params object[] call)
    {
        return ItemExtractionScrollOpenScripted() && CallScroll(itemExtractionScrollStage, itemExtractionScroll, call);
    }

    /// <summary>The window's state for the run's log: open, the scroll, the target and the made item's id.</summary>
    public (bool Open, long Scroll, long Target, int Made) ItemExtractionScrollStateScripted() =>
        ItemExtractionScrollOpen ? (true, itemExtractionScroll.ScrollUid, itemExtractionScroll.TargetUid, itemExtractionScroll.Made?.ItemId ?? 0) : default;

    /// <summary>The window closed as its close button closes it.</summary>
    public void ItemExtractionScrollCloseScripted() { if (ItemExtractionScrollOpen) itemExtractionScroll.RequestClose(); }
}
