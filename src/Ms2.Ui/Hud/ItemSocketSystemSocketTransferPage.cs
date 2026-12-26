using System.Globalization;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// ItemSocketSystemPageSocketTransfer (client/ms2/itemsocketsystempagesockettransfer.cpp, tab 3, the socket transfer page):
/// a skin with open, empty slots hands them to a skin of the same slot count with none open (ItemSocketSystem mode 12, the
/// server answers op 13 with both sockets). The sockets change only on the server's answer.
/// </summary>
public sealed class SocketTransferPage : ItemSocketSystemPage
{
    public const string SourceSlotName = "SocketTransferPage_selectedSourceSlot", TargetSlotName = "SocketTransferPage_selectedTargetSlot",
        IngredientsName = "SocketTransferPage_ingredient", SourceName = "SocketTransferPage_slots0", TargetName = "SocketTransferPage_slots1";
    public const string SelectSourceCall = Slot0Call, SelectTargetCall = Slot1Call;

    readonly List<Item> sourceItems = new();
    readonly List<Item> targetItems = new();
    readonly List<Item> ingredients = new();
    Item source, target;
    long sourceUid, highlightUid;
    object sourceControl, targetControl;

    /// <summary>m_state: 0 nothing selected, 1 a source picked, 2 the result shown.</summary>
    public int State { get; private set; }
    public Item Source => source;
    public Item Target => target;
    public IReadOnlyList<Item> SourceItems => sourceItems;
    public IReadOnlyList<Item> TargetItems => targetItems;

    /// <summary>vfunc_7 (@0x140c50330): m_socketTransferPage, the source items, both bag controls, the debug buttons hidden (no
    /// debug mode here), the source bag (0x435, 0x20), the target bag (0x415, 0x20) and the source slot (0x405, 0x20);
    /// initData {bagId0, bagId1, selectedSlotId}; state 0, both selections cleared.</summary>
    protected override void Init(object dialogRoot)
    {
        base.Init(dialogRoot);
        if (Root == null) return;
        RefreshSourceItems();
        CreateItemSlotBag(SourceName, sourceItems, 0x435, 0x20);
        CreateItemSlotBag(TargetName, targetItems, 0x415, 0x20);
        CreateItemInfoSlot(SourceSlotName, source, 0x405, 0x20);
        State = 0;
        Present();
    }

    protected override string RootName => "m_socketTransferPage";

    protected override void Present()
    {
        if (Drawn != null) return;
        sourceControl = Host.Child("m_slots0", Root) is { } s0 ? Host.Child("m_itemBag", s0) : null;
        targetControl = Host.Child("m_slots1", Root) is { } s1 ? Host.Child("m_itemBag", s1) : null;
        foreach (var name in new[] { "m_debugBtnAction", "m_debugBtnFillIngredient" })
            if (Host.Child(name, Root) is { } b) Host.SetVisible(b, false);
        Invoke("initData", Host.Obj(("bagId0", SourceName), ("bagId1", TargetName), ("selectedSlotId", SourceSlotName)));
        ClearListSelection(sourceControl);
        ClearListSelection(targetControl);
        if (Board.Moment != SocketMoment.Start) ToMovie(Board);
    }

    protected override void ToMovie(SocketBoard b)
    {
        switch (b.Moment)
        {
            case SocketMoment.Start: Invoke("playStart"); break;
            case SocketMoment.Chosen:
                var data = new List<(string, object)> { ("itemName", b.Name), ("ingredient", RowObjects(b.Lines)), ("ingredientEquipSlotId", b.OtherBinding) };
                if (b.Fee.Length > 0) data.Add(("transferFee", b.Fee));
                Invoke("playSelect", Host.Obj(data.ToArray()));
                if (b.OtherName.Length > 0) Invoke("selectTarget", Host.Obj(("targetName", b.OtherName)));
                break;
            default:
                Invoke("playSuccess", Host.Obj(("unlockSocketIndex", -1), ("arrSocket", RowTexts(b.Holes)), ("itemName", b.Name)));
                break;
        }
    }

    // ---- the drawn window --------------------------------------------------------------------------------------------------

    internal override int ListCount => 2;
    internal override SocketList List(int list) => list == 0
        ? new(SourceName, sourceItems.Count, State == 1 ? IndexOf(sourceItems, sourceUid) : -1, IndexOf(sourceItems, highlightUid), 1, Array.Empty<int>())
        : new(TargetName, source == null ? 0 : targetItems.Count, State == 1 && target != null ? IndexOf(targetItems, target.Uid) : -1, -1, 1, Array.Empty<int>());

    internal override void ChooseItem(int list, long uid)
    {
        if (list == 0) { if (IndexOf(sourceItems, uid) is >= 0 and var i) SelectSourceItem(sourceItems[i]); }
        else if (IndexOf(targetItems, uid) is >= 0 and var t) SelectTargetItem(targetItems[t]);
    }

    internal override string ButtonLabel => Label("$s_itemsocketsystem_sockettransfer_btn_transfer", "$s_itemsocketsystem_sockettransfer_btn_restart");
    internal override bool ButtonOn => State != 0;
    internal override void PressButton() => OnCallback(ClickActionCall, null);

    protected override void Recount()
    {
        if (State != 1 || source == null) return;
        ShowFee(UpdateIngredientCounts(IngredientsName, ingredients, source));
    }

    void ShowFee(long fee)
    {
        Board = Board with { Fee = FeeText(fee) };
        Shown?.Show(Board, false);
    }

    string FeeText(long fee) => fee != 0 ? ClientFormat.Format(Owner.T("s_itemenchant_fee"), AchieveTexts.Group(fee)) : "";

    /// <summary>Without its first item the page starts again; the second one leaves alone.</summary>
    protected override void DropGone()
    {
        if (State == 2 ? target != null && Owner.FindItem(target.Uid) == null : source != null && Owner.FindItem(source.Uid) == null) Restart();
        else if (State == 1 && target != null && !Owner.InInventory(target.Uid)) SelectSourceItem(source);
    }

    /// <summary>vfunc_1 and vfunc_2: the base, then FUN_140c52930.</summary>
    public override void Hide() { base.Hide(); if (!Owner.PaysOn(this)) Reset(); }
    public override void Close() { base.Close(); Reset(); }

    /// <summary>FUN_140c52930: the bags and slots dropped, the lists cleared, state 0.</summary>
    void Reset()
    {
        DestroyItemSlotBag(SourceName);
        DestroyItemSlotBag(TargetName);
        DestroyItemSlotBag(IngredientsName);
        DestroyItemInfoSlot(SourceSlotName);
        DestroyItemInfoSlot(TargetSlotName);
        source = target = null;
        ingredients.Clear(); sourceItems.Clear(); targetItems.Clear();
        sourceUid = highlightUid = 0;
        sourceControl = targetControl = null;
        State = 0;
    }

    /// <summary>CItemTransfer::CanTransferSocket: the transfer block's flag (m_b42) and the socket table's growth for the
    /// rarity (m_b41, CItemSocketTable::FUN_14062d980).</summary>
    bool CanTransferSocket(Item item) =>
        item.Record?.Transfer is { SocketTransferEnabled: true } && Model.Tables.ItemSockets.SocketCanGrow(item.Data, item.Rarity, Owner.Feature);

    static int FilledSlotCount(ItemSocket s) => s.Gems.Count(g => g != null && g.GemId != 0);

    /// <summary>FUN_140627e80 (itemsocketsystemutil.cpp): a skin that can transfer its socket, usable (FUN_140529560), with
    /// open slots and no gem in them, not a gacha dismantle item (CItem::FUN_140526160, m_dc).</summary>
    public bool CanBeSource(Item item)
    {
        if (item?.Data == null || !item.Data.HasSkinType) return false;
        if (!CanTransferSocket(item)) return false;
        if (item.Record?.Socket is not { } s || !ItemSocketScroll.CanUseSocket(item, Owner.Feature)) return false;
        if (s.Gems.Count == 0 || FilledSlotCount(s) != 0) return false;
        return item.Record.GachaDismantleId == 0;
    }

    /// <summary>FUN_140628050: a skin that can transfer its socket, usable, with no slot open and no gem.</summary>
    public bool CanBeTarget(Item item)
    {
        if (item?.Data == null || !item.Data.HasSkinType) return false;
        if (!CanTransferSocket(item)) return false;
        if (item.Record?.Socket is not { } s || !ItemSocketScroll.CanUseSocket(item, Owner.Feature)) return false;
        return s.Gems.Count == 0 && FilledSlotCount(s) == 0;
    }

    /// <summary>FUN_140628200: a source, a target and the same slot count.</summary>
    public bool Matches(Item a, Item b) =>
        CanBeSource(a) && CanBeTarget(b) && a.Record.Socket.MaxSlot == b.Record.Socket.MaxSlot;

    /// <summary>GetSocketTransferCost(open count, skin type) (@0x1406284a0): tag 0x58, 200 per open slot for a skin, else 0.</summary>
    public static (int Tag, int Count) TransferCost(int openCount, int skinType) => (0x58, skinType == 0 ? 0 : openCount * 200);

    /// <summary>RefreshSourceItems (@0x140c51050): the inventory's category 1 and the worn layer 1 items that can be a source.</summary>
    void RefreshSourceItems()
    {
        sourceItems.Clear();
        foreach (var it in Owner.InventoryItems(1))
            if (it?.Record?.Socket != null && ItemSocketScroll.CanUseSocket(it, Owner.Feature) && CanBeSource(it)) sourceItems.Add(it);
        foreach (var w in Owner.WornItems(1))
            if (w?.Record?.Socket != null && ItemSocketScroll.CanUseSocket(w, Owner.Feature) && CanBeSource(w)) sourceItems.Add(w);
    }

    /// <summary>RefreshTargetItems (@0x140c51410): the inventory's category 1 items that match the source; the bag resized.</summary>
    void RefreshTargetItems()
    {
        if (source?.Record?.Socket == null) return;
        targetItems.Clear();
        foreach (var it in Owner.InventoryItems(1))
            if (it != null && Matches(source, it)) targetItems.Add(it);
        RefreshBag(TargetName);
        if (targetControl != null) Host.Invoke(targetControl, "update");
    }

    /// <summary>vfunc_3 (@0x140c50e00): onIndexChangeSlot0, onIndexChangeSlot1 and onClickAction (state 1 asks the transfer,
    /// state 2 starts again).</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (Is(name, SelectSourceCall))
        {
            int i = IntArg(args, 0);
            SelectSourceItem(i >= 0 && i < sourceItems.Count ? sourceItems[i] : null);
            return true;
        }
        if (Is(name, SelectTargetCall))
        {
            int i = IntArg(args, 0);
            SelectTargetItem(i >= 0 && i < targetItems.Count ? targetItems[i] : null);
            return true;
        }
        if (Is(name, ClickActionCall))
        {
            if (State == 1) RequestTransfer();
            else if (State == 2) Restart();
            return true;
        }
        return false;
    }

    /// <summary>vfunc_5 (@0x140c50d50): the input on, then op 13 (OnTransferResult), 16 (FUN_140c53920) and 18.</summary>
    public override void OnPacket(ItemSocketSystemPacket p)
    {
        if (Root == null) return;
        SetInput(true);
        switch (p.Op)
        {
            case ItemSocketSystemOp.TransferResult: OnTransferResult(p); break;
            case ItemSocketSystemOp.Refresh: OnRefresh(); break;
            case ItemSocketSystemOp.Error: OnError(p); break;
        }
    }

    /// <summary>SelectSourceItem (@0x140c51680): the item found again (else invalid_target), the sound, its slot, playSelect
    /// {itemName, the ingredients}, state 1, the targets, their selection cleared.</summary>
    public void SelectSourceItem(Item item)
    {
        if (Root == null || item?.Data == null) return;
        if (Owner.FindItem(item.Uid) == null) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        if (item.Record?.Socket is not { MaxSlot: > 0 }) return;
        Owner.Sound(SocketUnlockPage.SelectSound);
        source = item;
        SetInfoSlotItem(SourceSlotName, source);
        var board = FillIngredientData(new SocketBoard { Moment = SocketMoment.Chosen, Uid = source.Uid, Binding = SourceSlotName, Name = ColoredName(source) });
        State = 1;
        sourceUid = source.Uid;
        SetBoard(board);
        RefreshTargetItems();
        ClearListSelection(targetControl);
    }

    /// <summary>SelectTargetItem (@0x140c51a60): in state 1 or 2 (else the selection cleared), the sound; state 2 starts again;
    /// the target found again and matched (else invalid_target_transfer), its slot, selectTarget {targetName}.</summary>
    public void SelectTargetItem(Item item)
    {
        if (Root == null || source?.Record?.Socket is not { MaxSlot: > 0 }) return;
        if (item?.Data == null) return;
        if (State is not (1 or 2)) { ClearListSelection(targetControl); return; }
        Owner.Sound(SocketUnlockPage.SelectSound);
        if (State == 2) { Restart(); return; }
        if (Owner.FindItem(item.Uid) == null) { Error("s_itemsocketsystem_error_invalid_target_transfer"); return; }
        if (item.Record?.Socket is not { MaxSlot: > 0 }) return;
        if (!Matches(source, item)) { Error("s_itemsocketsystem_error_invalid_target_transfer"); return; }
        target = item;
        SetInfoSlotItem(TargetSlotName, target);
        Board = Board with { OtherName = ColoredName(target) };
        Invoke("selectTarget", Host.Obj(("targetName", Board.OtherName)));
        Shown?.Show(Board, false);
    }

    /// <summary>RequestTransfer (@0x140c51fa0): the source found again (else invalid_target), a target (else
    /// invalid_target_transfer_null) in the inventory (else invalid_target_transfer), the cost covered (else lack_price), the
    /// pair matched; a target skin without a binding and no open slot asks first (ask_transfer_skin_first); else mode 12.</summary>
    void RequestTransfer()
    {
        if (source?.Data == null) return;
        long sUid = source.Uid;
        if (Owner.FindItem(sUid) == null) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        if (source.Record?.Socket is not { MaxSlot: > 0 } socket) return;
        if (target == null) { Error("s_itemsocketsystem_error_invalid_target_transfer_null"); return; }
        long tUid = target.Uid;
        if (!Owner.InInventory(tUid)) { Error("s_itemsocketsystem_error_invalid_target_transfer"); return; }
        var (tag, count) = TransferCost(socket.Gems.Count, source.Data.SkinType);
        if (count > 0 && Owner.CountByTag(tag) < count) { Error("s_itemsocketsystem_error_lack_price"); return; }
        if (target.Data == null || target.Record?.Socket is not { } targetSocket) return;
        if (!Matches(source, target)) { Error("s_itemsocketsystem_error_invalid_target_transfer"); return; }
        if (target.Data.HasSkinType && target.Record.Transfer is not { HasBinding: true } && targetSocket.Gems.Count == 0)
        {
            var box = MessageBoxQueue.CreateWithCallback(Owner.T("s_itemsocketsystem_socketunlock_msg_ask_transfer_skin_first"), 1, (button, _) =>
            {
                if (button == 0) SendTransfer(sUid, tUid);      // FUN_140c54210
                return true;
            });
            box.Args.Add(sUid.ToString(CultureInfo.InvariantCulture));
            box.Args.Add(tUid.ToString(CultureInfo.InvariantCulture));
            Owner.Question(box);
            return;
        }
        SendTransfer(sUid, tUid);
    }

    /// <summary>The pair the question named, as it is now: both still there and still fitting.</summary>
    void SendTransfer(long sUid, long tUid)
    {
        if (Owner.IsClosed || Owner.Waits != BoardWait.None) return;
        if (Owner.FindItem(sUid) is not { } from) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        if (!Owner.InInventory(tUid) || !Matches(from, Owner.FindItem(tUid))) { Error("s_itemsocketsystem_error_invalid_target_transfer"); return; }
        if (Owner.Ask(this, new ItemSocketTransferRequest(sUid, tUid), ItemSocketSystemOp.Transfer, sUid, tUid, pays: true)) SetInput(false);
    }

    /// <summary>FUN_140c527d0: nothing selected, both selections cleared, playStart.</summary>
    void Restart()
    {
        sourceUid = 0;
        source = target = null;
        SetInfoSlotItem(SourceSlotName, null);
        ClearListSelection(sourceControl);
        ClearListSelection(targetControl);
        State = 0;
        SetBoard(SocketBoard.Empty);
    }

    /// <summary>FillIngredientData (@0x140c52b20): the target slot and the ingredients dropped (FUN_140c52ac0); the cost rows,
    /// an empty target slot (0x405, 0x20), ingredientEquipSlotId and the fee.</summary>
    SocketBoard FillIngredientData(SocketBoard board)
    {
        DestroyItemInfoSlot(TargetSlotName);
        DestroyItemSlotBag(IngredientsName);
        target = null;
        ingredients.Clear();
        if (source?.Data == null || source.Record?.Socket is not { } socket) return board;
        var (tag, count) = TransferCost(socket.Gems.Count, source.Data.SkinType);
        var rows = BuildIngredientRows(IngredientsName, new[] { Model.Tables.Items.TagItemId(tag) }, new[] { Math.Max(count, 0) }, ingredients, source, out long fee);
        CreateItemInfoSlot(TargetSlotName, target, 0x405, 0x20);
        return board with { Lines = rows, OtherBinding = TargetSlotName, Fee = FeeText(fee) };
    }

    /// <summary>OnTransferResult (@0x140c533f0, op 13): the server's sockets go on the source and the target (FUN_1406295b0,
    /// each only when its uid matches) and the transfer block on the target; the source slot shows the target (as the exe);
    /// playSuccess {unlockSocketIndex -1, the target's rows, itemName} and the sound, state 2, both selections cleared, both
    /// items mark the restore, the sources again, the target highlighted.</summary>
    void OnTransferResult(ItemSocketSystemPacket p)
    {
        // The sockets belong to the items the answer names, also when others are put in by now.
        if (p.Socket != null && Owner.FindItem(p.Uid)?.Record is { Socket: not null } a) a.Socket = p.Socket;
        if (p.TargetSocket != null && Owner.FindItem(p.TargetUid)?.Record is { Socket: not null } b)
        {
            b.Socket = p.TargetSocket;
            if (p.Transfer != null) b.Transfer = p.Transfer;
        }
        if (source?.Record?.Socket == null || target == null || p.Uid != source.Uid || p.TargetUid != target.Uid) return;
        SetInfoSlotItem(SourceSlotName, target);
        sourceUid = 0;
        long uid = target.Uid;
        Owner.Sound(SocketUnlockPage.SuccessSound);
        State = 2;
        SetBoard(new SocketBoard
        {
            Moment = SocketMoment.Success, Uid = uid, Binding = SourceSlotName, Name = ColoredName(target), Holes = SocketRows(target),
        });
        ClearListSelection(targetControl);
        ClearListSelection(sourceControl);
        ClearSourceSelection();
        MarkRestoreIfWorn(source.Uid);
        MarkRestoreIfWorn(target.Uid);
        RefreshSourceItems();
        RefreshBag(SourceName);
        if (sourceControl != null) Host.Invoke(sourceControl, "update");
        SetHighlightUid(uid);
    }

    /// <summary>FUN_140c53920 (op 16): a GM (level 0x32) in state 1 gets the ingredient counts again.</summary>
    void OnRefresh()
    {
        if (source?.Data == null || Owner.GmLevel() < 0x32 || State != 1) return;
        ShowFee(UpdateIngredientCounts(IngredientsName, ingredients, source));
    }

    // ---- the item events ---------------------------------------------------------------------------------------------------

    public override void ItemUpdated(Item item)
    {
        if (Root == null || item == null) return;
        if (Renew(item, SourceName, sourceItems) && State == 1 && source?.Uid == item.Uid) { source = item; SetInfoSlotItem(SourceSlotName, item); }
        if (Renew(item, TargetName, targetItems) && State == 1 && target?.Uid == item.Uid) { target = item; SetInfoSlotItem(TargetSlotName, item); }
    }

    public override void ItemAdded(Item item)
    {
        if (Root == null || item == null) return;
        if (CanBeSource(item) && FindItemByUid(item.Uid, sourceItems, out _) == null) AddItemToBag(item, SourceName, sourceItems, sourceControl);
        if (source != null && Matches(source, item) && FindItemByUid(item.Uid, targetItems, out _) == null) AddItemToBag(item, TargetName, targetItems, targetControl);
    }

    public override void ItemRemoved(Item item, bool updating)
    {
        if (Root == null || item == null || updating) return;
        if (Owner.FindItem(item.Uid) == null) Drop(item, SourceName, sourceItems, sourceControl);
        if (!Owner.InInventory(item.Uid)) Drop(item, TargetName, targetItems, targetControl);
    }

    /// <summary>FUN_140c54030.</summary>
    void ClearSourceSelection()
    {
        var found = FindItemByUid(sourceUid, sourceItems, out _);
        ClearListSelection(sourceControl);
        if (found == null) sourceUid = 0;
    }

    /// <summary>FUN_140c54100: the old item's slot loses "new", the new one gets it.</summary>
    void SetHighlightUid(long uid)
    {
        if (highlightUid != uid && highlightUid != 0)
        {
            FindItemByUid(highlightUid, sourceItems, out int oldIndex);
            if (oldIndex >= 0) SetSlotNew(oldIndex, false);
        }
        if (uid != 0)
        {
            FindItemByUid(uid, sourceItems, out int index);
            if (index >= 0) SetSlotNew(index, true);
        }
        highlightUid = uid;
    }
}
