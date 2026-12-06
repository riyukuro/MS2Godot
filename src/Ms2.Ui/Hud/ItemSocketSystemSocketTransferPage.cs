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
    public const string SelectSourceCall = "onIndexChangeSlot0", SelectTargetCall = "onIndexChangeSlot1", ClickActionCall = "onClickAction";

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
        Root ??= Host.Child("m_socketTransferPage", dialogRoot);
        if (Root == null) return;
        base.Init(dialogRoot);
        RefreshSourceItems();
        sourceControl = Host.Child("m_slots0", Root) is { } s0 ? Host.Child("m_itemBag", s0) : null;
        targetControl = Host.Child("m_slots1", Root) is { } s1 ? Host.Child("m_itemBag", s1) : null;
        foreach (var name in new[] { "m_debugBtnAction", "m_debugBtnFillIngredient" })
            if (Host.Child(name, Root) is { } b) Host.SetVisible(b, false);
        CreateItemSlotBag(SourceName, sourceItems, 0x435, 0x20);
        CreateItemSlotBag(TargetName, targetItems, 0x415, 0x20);
        CreateItemInfoSlot(SourceSlotName, source, 0x405, 0x20);
        Invoke("initData", Host.Obj(("bagId0", SourceName), ("bagId1", TargetName), ("selectedSlotId", SourceSlotName)));
        State = 0;
        ClearListSelection(sourceControl);
        ClearListSelection(targetControl);
    }

    /// <summary>vfunc_1 and vfunc_2: the base, then FUN_140c52930.</summary>
    public override void Hide() { base.Hide(); Reset(); }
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
        source = target = null;
        if (Root == null || item?.Data == null) return;
        if (Owner.FindItem(item.Uid) == null) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        if (item.Record?.Socket is not { MaxSlot: > 0 }) return;
        Owner.Sound(SocketUnlockPage.SelectSound);
        source = item;
        SetInfoSlotItem(SourceSlotName, source);
        var data = new List<(string, object)> { ("itemName", ColoredName(source)) };
        FillIngredientData(data);
        Invoke("playSelect", Host.Obj(data.ToArray()));
        State = 1;
        sourceUid = source.Uid;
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
        target = item;
        if (!Matches(source, target)) { Error("s_itemsocketsystem_error_invalid_target_transfer"); return; }
        SetInfoSlotItem(TargetSlotName, target);
        Invoke("selectTarget", Host.Obj(("targetName", ColoredName(target))));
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
                if (button == 0) Owner.Send(new ItemSocketTransferRequest(sUid, tUid));      // FUN_140c54210
                return true;
            });
            box.Args.Add(sUid.ToString(CultureInfo.InvariantCulture));
            box.Args.Add(tUid.ToString(CultureInfo.InvariantCulture));
            Owner.ShowBox(box);
            return;
        }
        Owner.Send(new ItemSocketTransferRequest(sUid, tUid));
    }

    /// <summary>FUN_140c527d0: nothing selected, both selections cleared, playStart.</summary>
    void Restart()
    {
        sourceUid = 0;
        source = target = null;
        SetInfoSlotItem(SourceSlotName, null);
        ClearListSelection(sourceControl);
        ClearListSelection(targetControl);
        Invoke("playStart");
    }

    /// <summary>FillIngredientData (@0x140c52b20): the target slot and the ingredients dropped (FUN_140c52ac0); the cost rows,
    /// an empty target slot (0x405, 0x20), ingredientEquipSlotId and the fee.</summary>
    void FillIngredientData(List<(string, object)> data)
    {
        DestroyItemInfoSlot(TargetSlotName);
        DestroyItemSlotBag(IngredientsName);
        target = null;
        ingredients.Clear();
        if (source?.Data == null || source.Record?.Socket is not { } socket) return;
        var (tag, count) = TransferCost(socket.Gems.Count, source.Data.SkinType);
        var rows = BuildIngredientRows(IngredientsName, new[] { Model.Tables.Items.TagItemId(tag) }, new[] { Math.Max(count, 0) }, ingredients, source, out long fee);
        data.Add(("ingredient", rows));
        CreateItemInfoSlot(TargetSlotName, target, 0x405, 0x20);
        data.Add(("ingredientEquipSlotId", TargetSlotName));
        if (fee != 0) data.Add(("transferFee", ClientFormat.Format(Owner.T("s_itemenchant_fee"), AchieveTexts.Group(fee))));
    }

    /// <summary>FillSocketRows (@0x140c52f10): as the unlock page's, for the given item.</summary>
    void FillSocketRows(Item item, List<(string, object)> data, int unlockIndex)
    {
        if (item?.Data == null || item.Record?.Socket is not { MaxSlot: > 0 } socket) return;
        var rows = new List<object>();
        var tip = new ItemTooltip(Model, 0x20);
        long now = new DateTimeOffset(Model.Now).ToUnixTimeSeconds();
        foreach (var info in socket.Gems)
        {
            if (info == null || info.GemId == 0) { rows.Add(Owner.T("s_itemsocketsystem_socketunlock_row_socket_empty")); continue; }
            var gd = Model.Tables.Items.Get(info.GemId);
            rows.Add(ClientFormat.Format(Owner.T("s_itemsocketsystem_socketunlock_row_socket_stat"), Model.Tables.ItemName(info.GemId),
                gd != null ? tip.GemOptionText(gd) : "", tip.GemLockText(info, now)));
        }
        int locked = ItemSocketScroll.LockedSlotCount(socket);
        for (int i = 0; i < locked; i++) rows.Add(Owner.T("s_itemsocketsystem_socketunlock_row_socket_lock"));
        data.Add(("arrSocket", rows));
        data.Add(("unlockSocketIndex", unlockIndex));
    }

    /// <summary>OnTransferResult (@0x140c533f0, op 13): the server's sockets go on the source and the target (FUN_1406295b0,
    /// each only when its uid matches) and the transfer block on the target; the source slot shows the target (as the exe);
    /// playSuccess {unlockSocketIndex -1, the target's rows, itemName} and the sound, state 2, both selections cleared, both
    /// items mark the restore, the sources again, the target highlighted.</summary>
    void OnTransferResult(ItemSocketSystemPacket p)
    {
        if (source?.Record?.Socket == null || target == null) return;
        if (p.Uid == source.Uid && p.Socket != null)
        {
            source.Record.Socket = p.Socket;
            if (target.Record?.Socket != null && p.TargetUid == target.Uid && p.TargetSocket != null)
            {
                target.Record.Socket = p.TargetSocket;
                if (p.Transfer != null) target.Record.Transfer = p.Transfer;
            }
        }
        SetInfoSlotItem(SourceSlotName, target);
        var data = new List<(string, object)> { ("unlockSocketIndex", -1) };
        FillSocketRows(target, data, -1);
        data.Add(("itemName", ColoredName(target)));
        sourceUid = 0;
        long uid = target.Uid;
        Owner.Sound(SocketUnlockPage.SuccessSound);
        Invoke("playSuccess", Host.Obj(data.ToArray()));
        State = 2;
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
        UpdateIngredientCounts(IngredientsName, ingredients, source);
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
