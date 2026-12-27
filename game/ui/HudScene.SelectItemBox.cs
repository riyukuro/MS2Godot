using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The item boxes' dialogs: UISelectItemBoxDialog (0x4eff, <see cref="SelectItemBoxController"/>) that SelectItemBox opens
/// (@0x140d22430), and UIItemMultiOpenBoxDialog (0x4f88, <see cref="ItemMultiOpenBoxController"/>) that OnOpenItemBoxMulti
/// opens (@0x140d1dc60). Live only. The answers of RequestItemBox (ItemBox 0xAC) go to the multi open window.
/// </summary>
public partial class HudScene
{
    SelectItemBoxController selectItemBox;
    MovieDialog selectItemBoxMovie;
    ItemMultiOpenBoxController itemMultiOpen;
    MovieDialog itemMultiOpenMovie;
    Action<ItemBoxResult> itemBoxAnswer;

    bool SelectItemBoxOpen => selectItemBox != null && !selectItemBox.IsClosed;
    bool ItemMultiOpenOpen => itemMultiOpen != null && !itemMultiOpen.IsClosed;

    /// <summary>SelectItemBox (@0x140d22430): GetItemUseDialog(0x4eff); open returns; else SetItemUid and open.</summary>
    void OpenSelectItemBox(Item item)
    {
        if (SelectItemBoxOpen) return;
        if (selectItemBoxMovie != null) { selectItemBoxMovie.Host.Unload(); selectItemBoxMovie.QueueFree(); selectItemBoxMovie = null; }
        var tables = hudModel.Tables;
        var c = new SelectItemBoxController
        {
            ItemUid = item.Uid,
            // a box that has gone from the bag meanwhile is not there any more; without a session (a picture) the given one stands for it
            FindItem = uid => Ms2Godot.Net.LiveSession.Instance == null && uid == item.Uid ? item : BagItem(uid),
            HaveCount = BagCountOf,
            SystemSound = key => FieldAudio.Instance?.PlayUi(key),
            OpenContents = (box, indices) => inventory?.OpenItemBoxContents(box, indices),
            GetBoxItems = boxId =>
            {
                var me = inventory?.Wearer?.Invoke();
                return SelectItemBoxController.BoxRewards(tables, boxId, me?.JobGroup ?? 0, me?.Gender ?? 2);
            },
        };
        c.NoticeKey += key => SystemNoticeText(tables.Common(key) ?? "");
        c.Unloaded += WatchBag(c.BagChanged);
        c.Unloaded += () => { selectItemBoxMovie?.Host.Unload(); selectItemBoxMovie?.QueueFree(); selectItemBoxMovie = null; };
        selectItemBox = c;
        BindBoxAnswers();
        selectItemBoxMovie = NewSelectBoxView(c);
        GD.Print($"select item box: load={selectItemBoxMovie.Loaded}");
        uiRoot.AddChild(selectItemBoxMovie);
    }

    /// <summary>OnOpenItemBoxMulti's window (GetItemUseDialog(0x4f88), FUN_140c3f9d0): not opened again while open.</summary>
    void OpenItemMultiOpen(int itemId, int rarity, string args, int count)
    {
        if (ItemMultiOpenOpen) return;
        var live = Ms2Godot.Net.LiveSession.Instance;
        if (itemMultiOpenMovie != null)
        {
            // the old movie is unloaded directly, so its Unloaded never fires: its answer handler goes here
            if (live != null && itemBoxAnswer != null) live.ItemBoxResulted -= itemBoxAnswer;
            itemMultiOpenMovie.Host.Unload(); itemMultiOpenMovie.QueueFree(); itemMultiOpenMovie = null;
        }
        bool global = Gms2Community();
        var c = new ItemMultiOpenBoxController(hudModel.Tables.ItemBoxMultiOpenMaxCount)
        {
            NowMs = () => (long)Time.GetTicksMsec(),
            FindItemById = BagFirstById,                                                // FUN_140a5e2e0(m_180) (uiitemmultiopenboxdialog.cpp:101)
            InBag = id => BagFirstById(id) != null,
            // pInventory->AddFlags(2) (:72); the global client closes the bag instead and opens it again
            RefreshInventory = global ? null : () => { if (inventory != null && !inventory.IsClosed) inventory.AddFlags(); },
            CloseBag = global ? CloseOpenBag : null,
            ReopenBag = global ? () => { if (IsInsideTree()) OpenInventory(); } : null,
            Send = request => live?.SendItemBox(request),
            ShowNotice = text => MessageBoxQueue.Show(MessageBoxQueue.Create(0, text, null, "")),
        };
        c.State.Open(itemId, (short)rarity, args, count);
        // CSceneStateGame::OnItemBox (scenestategame.cpp:8416) forwards to the dialog only for an OpenItemBox or SelectItemBox item
        var tables = hudModel.Tables;
        Action<ItemBoxResult> answer = n =>
        {
            if (tables.Items.Get(n.ItemId) is { FunctionName: "OpenItemBox" or "SelectItemBox" }) c.OnItemBox(n);
        };
        itemBoxAnswer = answer;
        if (live != null) live.ItemBoxResulted += answer;
        c.Unloaded += () =>
        {
            if (live != null) live.ItemBoxResulted -= answer;
            if (itemBoxAnswer == answer) itemBoxAnswer = null;
            itemMultiOpenMovie?.Host.Unload(); itemMultiOpenMovie?.QueueFree(); itemMultiOpenMovie = null;
        };
        itemMultiOpen = c;
        BindBoxAnswers();
        itemMultiOpenMovie = NewMultiOpenView(c);
        GD.Print($"item multi open: load={itemMultiOpenMovie.Loaded}");
        uiRoot.AddChild(itemMultiOpenMovie);
    }

    bool CloseOpenBag()
    {
        if (inventory is not { IsClosed: false } bag) return false;
        bag.Close();
        return true;
    }

    /// <summary>--uigen-open selectitembox|multiopenbox: the dialog over a fixture item (no live session; the shot never sends).</summary>
    void OpenSelectItemBoxShot(bool multi)
    {
        var tables = hudModel.Tables;
        if (multi) { OpenItemMultiOpen(20300327, 1, "", 7); return; }
        for (int id = 20300000; id < 20400000; id++)
        {
            if (tables.Items.Get(id) is not { FunctionName: "SelectItemBox" } d || d.SelectItemBoxDropBoxId == 0) continue;
            var list = new List<ItemDropEntry>();
            tables.IndividualDrops.GetBoxItems(tables.Items, d.SelectItemBoxDropBoxId, 1, 0, false, list);
            if (list.Count == 0) continue;
            var item = Item.Create(tables.Items, id, 1);
            item.Uid = 1;
            OpenSelectItemBox(item);
            return;
        }
        GD.Print("select item box shot: no SelectItemBox item with a drop box");
    }
}
