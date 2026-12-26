using System.Globalization;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// ItemSocketSystemPageSocketUnlock (client/ms2/uiitemsocketsystemdialog.cpp, tab 2, the socket unlock page): the socketed
/// equipment, the same equipment to spend on the unlock, the selected item and its socket rows. Picking an item with locked
/// slots stages it (ItemSocketSystem mode 2, the server answers op 3 with the success rate); the action button asks the unlock
/// (mode 0 with the picked equipment, op 1 answers). The socket rows change only on the server's answer.
/// </summary>
public sealed class SocketUnlockPage : ItemSocketSystemPage
{
    public const string SourceName = "SocketUnlockPage_slots0", EquipName = "SocketUnlockPage_slots1",
        SelectedName = "SocketUnlockPage_selectedSlot", IngredientsName = "SocketUnlockPage_ingredients",
        IngredientEquipName = "SocketUnlockPage_ingredientEquipSlot";
    public const string SelectSourceCall = Slot0Call, SelectIngredientCall = Slot1Call;
    /// <summary>s_strSelectSound and s_strSuccessSound.</summary>
    public const string SelectSound = "System_Gemstone_button_01", SuccessSound = "System_Gemstone_Success_01";

    readonly List<Item> sourceItems = new();
    readonly List<Item> ingredientEquips = new();
    readonly List<Item> ingredients = new();
    Item selected;
    long selectedUid, highlightUid;
    object sourceControl, ingredientControl, actionButton;
    Func<object[], object> sourceHandler, ingredientHandler, actionHandler;
    /// <summary>The pieces put in, in the order they were taken. The movie's list keeps its own marks, which are read back into this.</summary>
    readonly List<long> picks = new();

    /// <summary>m_state: 0 nothing selected, 1 an item staged, 2 the result shown.</summary>
    public int State { get; private set; }
    public Item Selected => selected;
    public IReadOnlyList<Item> SourceItems => sourceItems;
    public IReadOnlyList<Item> IngredientEquips => ingredientEquips;
    public IReadOnlyList<Item> Ingredients => ingredients;
    /// <summary>The multi-select list's picks (tests); the movie's getSelectedList unless set.</summary>
    public Func<List<uint>> SelectedOverride;

    /// <summary>
    /// vfunc_7: m_socketUnlockPage, the source items (FUN_140f7e8d0) and the ingredient equipment (FUN_140f7ec20); m_slots0's
    /// bag takes "listIndexChange" (FUN_140f82d50 → SelectSourceItem), m_slots1's multi-select bag "itemClick" when the unlock
    /// takes 2 pieces (FUN_140f82ba0) or else "listIndexChange" (FUN_140f82e10 → SelectIngredientEquip), m_btnAction
    /// "buttonClick" (OnActionButtonClick); the debug buttons hidden (no debug mode here); the source bag (0x435, 0x20), the
    /// ingredient equipment bag (0x415, 0x20) and the selected slot (0x405, 0x20); initData {bagId0, bagId1, selectedSlotId,
    /// bag1Data {maxSelectedCount, toggleRenderer}}; state 0, both selections cleared.
    /// </summary>
    protected override void Init(object dialogRoot)
    {
        base.Init(dialogRoot);
        if (Root == null) return;
        BuildSourceItems();
        BuildIngredientEquips();
        CreateItemSlotBag(SourceName, sourceItems, 0x435, 0x20);
        CreateItemSlotBag(EquipName, ingredientEquips, 0x415, 0x20);
        CreateItemInfoSlot(SelectedName, selected, 0x405, 0x20);
        State = 0;
        Present();
    }

    protected override string RootName => "m_socketUnlockPage";

    protected override void Present()
    {
        if (Drawn != null) return;
        bool multi = NeedCount > 1;
        sourceControl = Host.Child("m_slots0", Root) is { } s0 ? Host.Child("m_itemBag", s0) : null;
        if (sourceControl != null)
            Host.Invoke(sourceControl, "addEventListener", "listIndexChange",
                sourceHandler ??= a => { Host.RT.Guard("socket unlock source", () => OnCallback(SelectSourceCall, new object[] { EventIndex(a) })); return null; }, false, 0, false);
        ingredientControl = Host.Child("m_slots1", Root) is { } s1 ? Host.Child("m_itemBag", s1) : null;
        if (ingredientControl != null)
        {
            ingredientHandler ??= a => { Host.RT.Guard("socket unlock ingredient", () => OnIngredientEvent(a)); return null; };
            Host.Invoke(ingredientControl, "addEventListener", multi ? "itemClick" : "listIndexChange", ingredientHandler, false, 0, false);
        }
        actionButton = Host.Child("m_btnAction", Root);
        if (actionButton != null)
            Host.Invoke(actionButton, "addEventListener", "buttonClick",
                actionHandler ??= _ => { Host.RT.Guard("socket unlock action", () => OnCallback(ClickActionCall, null)); return null; }, false, 0, false);
        foreach (var name in new[] { "m_debugBtnAction", "m_debugBtnFillIngredient" })
            if (Host.Child(name, Root) is { } b) Host.SetVisible(b, false);
        Invoke("initData", Host.Obj(("bagId0", SourceName), ("bagId1", EquipName), ("selectedSlotId", SelectedName),
            ("bag1Data", Host.Obj(("maxSelectedCount", NeedCount), ("toggleRenderer", multi)))));
        ClearListSelection(sourceControl);
        ClearListSelection(ingredientControl);
        if (Board.Moment == SocketMoment.Start) return;
        // The movie's list starts without marks: the pieces are put in again there.
        picks.Clear();
        if (Board.EquipNeed > 0) Board = Board with { EquipCount = PickedText() };
        ToMovie(Board);
    }

    protected override void ToMovie(SocketBoard b)
    {
        if (b.Moment == SocketMoment.Start) { Invoke("playStart"); return; }
        var data = new List<(string, object)>();
        if (b.Moment == SocketMoment.Chosen)
        {
            data.Add(("itemName", b.Name));
            if (b.Notice.Length > 0) data.Add(("unlockAllNotice", b.Notice));
            else
            {
                data.Add(("successProb", b.Chance));
                data.Add(("noSelect", b.EquipNeed == 0));
                data.Add(("ingredient", RowObjects(b.Lines)));
                if (b.Fee.Length > 0) data.Add(("unlockFee", b.Fee));
                data.Add(("ingredientEquipSlotId", b.EquipBinding));
                data.Add(("showIngredientEquipSlotEffect", NeedCount <= 1));
                data.Add(("needIngredientEquipCount", NeedCount));
                data.Add(("ingredientEquipCountText", b.EquipCount));
                data.Add(("saleDesc", b.Sale));
            }
        }
        if (b.Holes.Count > 0) data.Add(("arrSocket", RowTexts(b.Holes)));
        data.Add(("unlockSocketIndex", b.Opening));
        Invoke(b.Moment switch { SocketMoment.Success => "playSuccess", SocketMoment.Fail => "playFail", _ => "playSelect" }, Host.Obj(data.ToArray()));
    }

    // ---- a drawn window ------------------------------------------------------------------------------------------------

    internal override string ButtonLabel => Label("$s_itemsocketsystem_socketunlock_btn_unlock", "$s_itemsocketsystem_socketunlock_btn_restart");
    internal override bool ButtonOn => State is 1 or 2;
    internal override void PressButton() => OnCallback(ClickActionCall, null);
    internal override int ListCount => 2;
    internal override SocketList List(int list) => list == 0
        ? new(SourceName, sourceItems.Count, State == 1 ? IndexOf(sourceItems, selectedUid) : -1, IndexOf(sourceItems, highlightUid), 1, Array.Empty<int>())
        : new(EquipName, ingredientEquips.Count, -1, -1, NeedCount, PickedIndices());

    /// <summary>A piece already put in is taken out again where the unlock uses up several.</summary>
    internal override void ChooseItem(int list, long uid)
    {
        if (list == 0) { if (IndexOf(sourceItems, uid) is >= 0 and var i) SelectSourceItem(sourceItems[i]); return; }
        if (IndexOf(ingredientEquips, uid) is not (>= 0 and var j)) return;
        if (picks.Contains(uid))
        {
            if (NeedCount <= 1) return;
            picks.Remove(uid);
            PicksChanged();
        }
        else if (NeedCount <= 1 || picks.Count < NeedCount) SelectIngredientEquip(ingredientEquips[j]);
    }

    int[] PickedIndices() => picks.Select(u => IndexOf(ingredientEquips, u)).Where(i => i >= 0).ToArray();
    string PickedText() => NeedCount > 1 ? GetIngredientCountText(picks.Count, NeedCount) : "";

    /// <summary>The slot and the count of the pieces put in.</summary>
    void PicksChanged()
    {
        if (Drawn == null) return;
        if (NeedCount <= 1) SetInfoSlotItem(IngredientEquipName, picks.Count > 0 ? Owner.FindItem(picks[^1]) : null);
        Board = Board with { EquipCount = PickedText() };
        Shown?.Show(Board, false);
    }

    /// <summary>Without its item the page starts again; a piece that is gone is no longer put in.</summary>
    protected override void DropGone()
    {
        if (selected != null && Owner.FindItem(selected.Uid) == null) { Clear(); return; }
        if (picks.RemoveAll(u => Owner.FindItem(u) == null) > 0) { if (Drawn != null) PicksChanged(); else UpdateIngredientEquipCount(); }
    }

    protected override void Recount()
    {
        if (State != 1 || selected?.Data == null || ingredients.Count == 0) return;
        long fee = UpdateIngredientCounts(IngredientsName, ingredients, selected, SocketUnlockSaleOf(selected));   // :938-948
        Board = Board with { Fee = FeeText(fee) };
        Shown?.Show(Board, false);
    }

    string FeeText(long fee) => fee != 0 ? ClientFormat.Format(Owner.T("s_itemenchant_fee"), AchieveTexts.Group(fee)) : "";

    /// <summary>vfunc_1 and vfunc_2: the base, then FUN_140f80f30 (the bags and slots dropped, the lists cleared, state 0).</summary>
    public override void Hide() { base.Hide(); if (!Owner.PaysOn(this)) Reset(); }
    public override void Close() { base.Close(); Reset(); }

    void Reset()
    {
        if (sourceControl != null && sourceHandler != null) Host.Invoke(sourceControl, "removeEventListener", "listIndexChange", sourceHandler, false);
        if (ingredientControl != null && ingredientHandler != null)
        {
            Host.Invoke(ingredientControl, "removeEventListener", "itemClick", ingredientHandler, false);
            Host.Invoke(ingredientControl, "removeEventListener", "listIndexChange", ingredientHandler, false);
        }
        if (actionButton != null && actionHandler != null) Host.Invoke(actionButton, "removeEventListener", "buttonClick", actionHandler, false);
        DestroyItemSlotBag(SourceName);
        DestroyItemSlotBag(EquipName);
        DestroyItemSlotBag(IngredientsName);
        DestroyItemInfoSlot(SelectedName);
        DestroyItemInfoSlot(IngredientEquipName);
        selected = null;
        ingredients.Clear(); sourceItems.Clear(); ingredientEquips.Clear(); picks.Clear();
        selectedUid = highlightUid = 0;
        sourceControl = ingredientControl = actionButton = null;
        State = 0;
        Board = SocketBoard.Empty;
    }

    int EventIndex(object[] a)
    {
        var ev = a is { Length: > 0 } ? a[0] : null;
        var v = ev == null ? null : Host.Get(ev, "index");
        return Rt.IsNullish(v) ? -1 : Rt.ToInt32(v);
    }

    /// <summary>FUN_140628350: the unlock takes 2 pieces of equipment with feature 0xfd, else 1.</summary>
    int NeedCount => Owner.Feature(0xfd) ? 2 : 1;

    /// <summary>FUN_140627c10: the item takes equipment pieces (not a skin).</summary>
    static bool TakesEquipment(Item item) => item?.Data != null && !item.Data.HasSkinType;

    long Now() => new DateTimeOffset(Model.Now).ToUnixTimeSeconds();

    /// <summary>FUN_140f7e8d0: the inventory's categories 0 and 1 items with a usable socket that has slots (FUN_140529560),
    /// then the worn layers 0 and 1 items with a socket that has slots.</summary>
    void BuildSourceItems()
    {
        sourceItems.Clear();
        foreach (int cat in new[] { 0, 1 })
            foreach (var it in Owner.InventoryItems(cat))
                if (it?.Record?.Socket is { MaxSlot: > 0 } && ItemSocketScroll.CanUseSocket(it, Owner.Feature)) sourceItems.Add(it);
        foreach (int layer in new[] { 0, 1 })
            foreach (var w in Owner.WornItems(layer))
                if (w?.Record?.Socket is { MaxSlot: > 0 }) sourceItems.Add(w);
    }

    /// <summary>FUN_140f7ec20: with a selected item that takes equipment, the inventory's categories 0 and 1 items with a usable
    /// socket that EnableSocketUnlockFunction matches; the bag resized and the control updated.</summary>
    void BuildIngredientEquips()
    {
        if (selected?.Record?.Socket == null) return;
        ingredientEquips.Clear();
        if (TakesEquipment(selected))
        {
            foreach (int cat in new[] { 0, 1 })
                foreach (var it in Owner.InventoryItems(cat))
                    if (CanBePiece(it)) ingredientEquips.Add(it);
        }
        RefreshBag(EquipName);
        if (ingredientControl != null) Host.Invoke(ingredientControl, "update");
    }

    bool CanBePiece(Item item) => ItemSocketScroll.CanUseSocket(item, Owner.Feature) && Matches(selected, item);

    /// <summary>CItemSocketSystemUtil::EnableSocketUnlockFunction::InitPair (itemsocketsystemutil.cpp): Init(source) then
    /// Matches(item): not the same uid; the same origin id and rarity; a socket with slots and the same open count; not expired
    /// (FUN_140528980); a PC bang item only with the PC bang grade (FUN_141658f30), a vip item only for a vip (IsVip); not
    /// locked (FUN_140528e20) and no locked gem (HasLockedGem).</summary>
    public bool Matches(Item source, Item item)
    {
        if (source?.Data == null || source.Record?.Socket is not { } own) return false;
        if (item?.Data == null) return false;
        if (source.Uid == item.Uid) return false;
        if (source.Data.OriginOrItemId != item.Data.OriginOrItemId || source.Rarity != item.Rarity) return false;
        if (item.Record?.Socket is not { MaxSlot: > 0 } socket) return false;
        if (own.Gems.Count != socket.Gems.Count) return false;
        long now = Now();
        if (item.ExpiryTime > 0 && item.ExpiryTime <= now) return false;
        if (item.Data.PCBang && !Owner.PcBang()) return false;
        if (item.Data.Vip && !Owner.Vip()) return false;
        if (ItemTradeRules.IsLocked(item, now)) return false;
        if (!ItemTradeRules.NoLockedGem(socket, now)) return false;
        return true;
    }

    /// <summary>vfunc_3: onIndexChangeSlot0 (a source item), onIndexChangeSlot1 (an ingredient piece) and onClickAction (state
    /// 1 asks the unlock, state 2 starts again).</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (Is(name, SelectSourceCall))
        {
            int i = IntArg(args, 0);
            SelectSourceItem(i >= 0 && i < sourceItems.Count ? sourceItems[i] : null);
            return true;
        }
        if (Is(name, SelectIngredientCall))
        {
            int i = IntArg(args, 0);
            SelectIngredientEquip(i >= 0 && i < ingredientEquips.Count ? ingredientEquips[i] : null);
            return true;
        }
        if (Is(name, ClickActionCall))
        {
            if (State == 1) RequestUnlock();
            else if (State == 2) Restart();
            return true;
        }
        return false;
    }

    /// <summary>FUN_140f82ba0 (itemClick, two pieces): a renderer now selected picks its piece, one dropped updates the count;
    /// FUN_140f82e10 (listIndexChange, one piece): the piece at the index.</summary>
    void OnIngredientEvent(object[] a)
    {
        int index = EventIndex(a);
        if (NeedCount <= 1)
        {
            SelectIngredientEquip(index >= 0 && index < ingredientEquips.Count ? ingredientEquips[index] : null);
            return;
        }
        var ev = a is { Length: > 0 } ? a[0] : null;
        var row = ev == null ? null : Host.Get(ev, "itemRenderer");
        if (Rt.IsNullish(row)) return;
        if (Rt.ToBoolean(Host.Get(row, "selected"))) SelectIngredientEquip(index >= 0 && index < ingredientEquips.Count ? ingredientEquips[index] : null);
        else UpdateIngredientEquipCount();
    }

    /// <summary>vfunc_5: the input on, then op 1 (OnUnlockResult), 3 (OnSelectItemResult), 16 (FUN_140f826b0) and 18.</summary>
    public override void OnPacket(ItemSocketSystemPacket p)
    {
        if (Root == null) return;
        SetInput(true);
        switch (p.Op)
        {
            case ItemSocketSystemOp.UnlockResult: OnUnlockResult(p); break;
            case ItemSocketSystemOp.StageUnlockResult when Asked != null: OnSelectItemResult(p); break;
            case ItemSocketSystemOp.Refresh: OnRefresh(); break;
            case ItemSocketSystemOp.Error: OnError(p); break;
        }
    }

    /// <summary>SelectSourceItem (@0x140f7ef70): the item found again (else invalid_target), the sound; all slots open shows it
    /// at once (SetSelectedItem), else mode 2 stages it and the input waits for op 3.</summary>
    public void SelectSourceItem(Item item)
    {
        if (Root == null || item?.Data == null) return;
        if (Owner.FindItem(item.Uid) == null) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        var socket = item.Record?.Socket;
        if (socket == null || socket.MaxSlot == 0) return;
        Owner.Sound(SelectSound);
        if (ItemSocketScroll.LockedSlotCount(socket) == 0) { SetSelectedItem(item); return; }
        if (Owner.Ask(this, new ItemSocketStageUnlockRequest(item.Uid), ItemSocketSystemOp.StageUnlock, item.Uid)) SetInput(false);
    }

    /// <summary>FUN_140f7f2e0: every slot open: the ingredients dropped, the item shown with the "unlock all" notice and its rows,
    /// playSelect, state 1.</summary>
    void SetSelectedItem(Item item)
    {
        ClearIngredients();
        selected = item;
        State = 1;
        selectedUid = selected.Uid;
        SetInfoSlotItem(SelectedName, selected);
        SetBoard(new SocketBoard
        {
            Moment = SocketMoment.Chosen, Uid = selected.Uid, Binding = SelectedName, Name = ColoredName(selected),
            Notice = "$s_itemsocketsystem_socketunlock_msg_unlock_all", Holes = SocketRows(selected),
        });
        // Nothing is used up any more: the pieces of the item before leave the list.
        ingredientEquips.Clear();
        RefreshBag(EquipName);
        if (ingredientControl != null) Host.Invoke(ingredientControl, "update");
    }

    /// <summary>SelectIngredientEquip (@0x140f7f6c0): with locked slots in state 1 or 2 (else the selection cleared); a piece
    /// of rarity 5 or more with a high roll (FUN_1409e4950) asks first in box 0x11 (its rows, a line break and
    /// s_itemsocketsystem_socketunlock_msg_ask_high_sa_option_item, the item, buttons 0x475 / 0x476) whose yes is
    /// ConfirmIngredientEquip (FUN_140f83560); else ConfirmIngredientEquip.</summary>
    public void SelectIngredientEquip(Item item)
    {
        if (Root == null || selected?.Record?.Socket is not { MaxSlot: > 0 } socket) return;
        if (item?.Data == null) return;
        if (ItemSocketScroll.LockedSlotCount(socket) == 0 || State is not (1 or 2)) { ClearListSelection(ingredientControl); return; }
        var tip = new ItemTooltip(Model, 0x20);
        string highSa = tip.RemakeHighRollText(item, out bool best);
        if (item.Rarity >= 5 && best)
        {
            var box = MessageBoxQueue.Create(0x11, highSa + "\n" + Owner.T("s_itemsocketsystem_socketunlock_msg_ask_high_sa_option_item"), null, "");
            long uid = item.Uid;
            box.Callback = (button, _) =>
            {
                if (button == 0 && FindItemByUid(uid, ingredientEquips, out int _) is { } found) ConfirmIngredientEquip(found);
                return true;
            };
            box.ItemUid = uid;
            box.SetItemEntry(item, tip.Name(item), 1, 0, -1, -1, 1, Model.Tables.Items.TextColor);
            box.SetButtonLabelIds(0x475, 0x476, 0);
            Owner.Question(box);
            return;
        }
        ConfirmIngredientEquip(item);
    }

    /// <summary>ConfirmIngredientEquip (@0x140f7fa20): the same checks, the sound; state 2 starts again; the piece found again
    /// and matched (else invalid_target_ingredient), its slot, selectIngredientEquip and the count.</summary>
    void ConfirmIngredientEquip(Item item)
    {
        if (Root == null || selected?.Record?.Socket is not { MaxSlot: > 0 } socket) return;
        if (item?.Data == null) return;
        if (ItemSocketScroll.LockedSlotCount(socket) == 0 || State is not (1 or 2)) { ClearListSelection(ingredientControl); return; }
        Owner.Sound(SelectSound);
        if (State == 2) { Restart(); return; }
        if (Owner.FindItem(item.Uid) == null) { Error("s_itemsocketsystem_error_invalid_target_ingredient"); return; }
        if (item.Record?.Socket is not { MaxSlot: > 0 }) return;
        if (!Matches(selected, item)) { Error("s_itemsocketsystem_error_invalid_target_ingredient"); return; }
        if (NeedCount <= 1) picks.Clear();
        if (!picks.Contains(item.Uid)) picks.Add(item.Uid);
        SetInfoSlotItem(IngredientEquipName, item);
        Invoke("selectIngredientEquip");
        if (Drawn != null) PicksChanged(); else UpdateIngredientEquipCount();
    }

    /// <summary>The multi-select list's picks: getSelectedList(array) fills the array with the rows' indices.</summary>
    List<uint> PickedRows()
    {
        if (SelectedOverride != null) return SelectedOverride();
        if (Drawn != null) return PickedIndices().Select(i => (uint)i).ToList();
        var r = new List<uint>();
        if (ingredientControl == null) return r;
        var arr = new AsArray(Host.RT);
        Host.Invoke(ingredientControl, "getSelectedList", arr);
        foreach (var v in arr.Items) r.Add(Rt.ToUint32(v));
        return r;
    }

    /// <summary>
    /// RequestUnlock (@0x140f80160): the item found again (else invalid_target), slots left to open (else socket_unlock_all);
    /// an item that takes equipment needs exactly FUN_140628350 picks found in the bag (ingredient_null / ingredient_count /
    /// ingredient); each GetSocketUnlockCost ingredient covered (a missing meso-tag unit is 1000 meso the purse must cover, else
    /// lack_price); a picked piece with gems asks first (ask_unlock_ingredient_in_gemstone), a skin without a binding and no
    /// open slot asks first (ask_unlock_skin_first); else mode 0 with the item and the picks.
    /// </summary>
    void RequestUnlock()
    {
        if (selected?.Data == null) return;
        long uid = selected.Uid;
        if (Owner.FindItem(uid) == null) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        var socket = selected.Record?.Socket;
        if (socket == null) return;
        if (ItemSocketScroll.LockedSlotCount(socket) == 0) { Error("s_itemsocketsystem_error_socket_unlock_all"); return; }
        var used = new List<Item>();
        if (TakesEquipment(selected) && (ingredientControl != null || SelectedOverride != null || Drawn != null))
        {
            int need = NeedCount;
            var rows = PickedRows();
            if (rows.Count == 0) { Error("s_itemsocketsystem_error_invalid_target_ingredient_null"); return; }
            if (rows.Count != need) { Error("s_itemsocketsystem_error_invalid_target_ingredient_count"); return; }
            foreach (uint index in rows)
            {
                var item = index < (uint)ingredientEquips.Count ? ingredientEquips[(int)index] : null;
                if (item == null || Owner.FindItem(item.Uid) == null) { Error("s_itemsocketsystem_error_invalid_target_ingredient"); return; }
                used.Add(item);
            }
        }
        var sale = SocketUnlockSaleOf(selected);                                 // :650-657
        foreach (var (tag, baseCount) in UnlockCost(selected, Owner.Region))
        {
            int have = Owner.CountByTag(tag), count = NeededCount(baseCount, sale);
            if (have >= count) continue;
            if (tag == MesoTag && (long)(count - have) * FeePerUnit <= Owner.Meso()) continue;
            Error("s_itemsocketsystem_error_lack_price");
            return;
        }
        if (TakesEquipment(selected))
        {
            foreach (var item in used)
            {
                var s = item?.Record?.Socket;
                if (s == null || s.Gems.Count != socket.Gems.Count) continue;
                if (s.Gems.Any(g => (g?.GemId ?? 0) != 0))
                {
                    AskUnlock("s_itemsocketsystem_socketunlock_msg_ask_unlock_ingredient_in_gemstone", uid, used);
                    return;
                }
            }
        }
        if (selected.Data.HasSkinType && selected.Record?.Transfer is not { HasBinding: true } && socket.Gems.Count == 0)
        {
            AskUnlock("s_itemsocketsystem_socketunlock_msg_ask_unlock_skin_first", uid, used);
            return;
        }
        Unlock(uid, used.Select(p => p.Uid).ToList());
    }

    /// <summary>Mode 0. After a question the item and the pieces are still the ones it was asked about.</summary>
    void Unlock(long uid, List<long> uids)
    {
        if (Owner.IsClosed || Root == null || State != 1 || selected?.Uid != uid) return;
        if (Owner.FindItem(uid) == null) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        if (uids.Exists(u => Owner.FindItem(u) == null)) { Error("s_itemsocketsystem_error_invalid_target_ingredient"); return; }
        if (Owner.Ask(this, new ItemSocketUnlockRequest(uid, uids), ItemSocketSystemOp.Unlock, uid, pays: true)) SetInput(false);
    }

    /// <summary>FUN_140f7ff50: a yes / no box (FUN_140d74090) of the common text with the uid, the count and the picks' uids;
    /// yes sends mode 0 (FUN_140f83440).</summary>
    void AskUnlock(string key, long uid, List<Item> used)
    {
        var uids = used.Select(p => p?.Uid ?? 0).ToList();
        var box = MessageBoxQueue.CreateWithCallback(Owner.T(key), 1, (button, _) =>
        {
            if (button == 0) Unlock(uid, uids);
            return true;
        });
        box.Args.Add(uid.ToString(CultureInfo.InvariantCulture));
        box.Args.Add(uids.Count.ToString(CultureInfo.InvariantCulture));
        foreach (long u in uids) box.Args.Add(u.ToString(CultureInfo.InvariantCulture));
        Owner.Question(box);
    }

    /// <summary>GetSocketUnlockCost(rarity, required level, skin type) (itemsocketsystemutil.cpp @0x140628390): a skin takes 690
    /// of tag 0x58; else tag 0x60 at (max(level, 50) capped to 56 (region 3: 50) − 50) × 20 + 200, times max(rarity − 3, 1).
    /// The sale (<see cref="ItemSocketSystemPage.SocketUnlockSale"/>) lowers each count after this.</summary>
    public static IReadOnlyList<(int Tag, int Count)> UnlockCost(int rarity, int requiredLevel, int skinType, int region)
    {
        if (skinType > 0) return new[] { (0x58, 0x2b2) };
        int rate = (ushort)requiredLevel;
        if (rate < 0x32) rate = 0x32;
        rate = region != 3 ? Math.Min(0x38, rate) : 0x32;
        int price = (Math.Max(rate - 0x32, 0) * 0x14 + 200) * Math.Max(rarity - 3, 1);
        return new[] { (MesoTag, price) };
    }

    static IReadOnlyList<(int Tag, int Count)> UnlockCost(Item item, int region) =>
        UnlockCost(item.Rarity, item.Data.LevelLimit, item.Data.SkinType, region);

    /// <summary>FUN_140f80d70: a selected item with slots still locked keeps its selection (FUN_140f832f0); else nothing
    /// selected and playStart.</summary>
    void Restart()
    {
        if (selectedUid != 0 && Owner.FindItem(selectedUid) is { Record.Socket: { } s } && ItemSocketScroll.LockedSlotCount(s) > 0)
        {
            if (Drawn != null) SelectSourceItem(Owner.FindItem(selectedUid)); else SyncSourceSelection();
            return;
        }
        Clear();
    }

    void Clear()
    {
        ClearIngredients();
        State = 0;
        selectedUid = 0;
        selected = null;
        SetInfoSlotItem(SelectedName, null);
        ClearListSelection(sourceControl);
        SetBoard(SocketBoard.Empty);
    }

    /// <summary>FUN_140f832f0: the source list's selection on the selected item, cleared when it is gone.</summary>
    void SyncSourceSelection()
    {
        FindItemByUid(selectedUid, sourceItems, out int index);
        if (index < 0) { ClearListSelection(sourceControl); selectedUid = 0; return; }
        if (sourceControl == null) return;
        var cur = Host.Get(sourceControl, "selectedIndex");
        if (!Rt.IsNullish(cur) && Rt.ToInt32(cur) == index) return;
        Host.Set(sourceControl, "selectedIndex", index);
        Host.Invoke(sourceControl, "validateNow");
    }

    /// <summary>ClearIngredients (@0x140f810b0): the ingredient equipment slot and the ingredients bag dropped.</summary>
    void ClearIngredients()
    {
        DestroyItemInfoSlot(IngredientEquipName);
        DestroyItemSlotBag(IngredientsName);
        ingredients.Clear();
        picks.Clear();
    }

    /// <summary>FUN_140f81100: the cost rows (BuildIngredientRows), the fee, the ingredient equipment slot (two pieces: a 0x415
    /// slot of the item's id, rarity and open count with flags 0x6800, no effect; one piece: an empty 0x405 slot with the
    /// effect), the needed count and its text, the sale text (:809-819).</summary>
    SocketBoard WithIngredients(SocketBoard board)
    {
        ClearIngredients();
        if (selected?.Data == null || selected.Record?.Socket is not { } socket) return board;
        var cost = UnlockCost(selected, Owner.Region);
        var ids = cost.Select(c => Model.Tables.Items.TagItemId(c.Tag)).ToList();
        var counts = cost.Select(c => c.Count).ToList();
        var sale = SocketUnlockSaleOf(selected);                                 // :774-781
        var rows = BuildIngredientRows(IngredientsName, ids, counts, ingredients, selected, out long fee, sale);
        int need = NeedCount;
        Item equipItem = null;
        int icon = 0x405, flags = 0x20;
        if (need > 1)
        {
            icon = 0x415;
            flags = 0x6800;
            equipItem = Item.Create(Model.Tables.Items, selected.ItemId, selected.Rarity);
            if (equipItem != null)
            {
                var rec = new EquipItem
                {
                    Id = selected.ItemId, Rarity = selected.Rarity, Amount = 1, Options = Model.Tables.ItemOptions.MadeOptions(equipItem),
                };
                rec.Socket = new ItemSocket { MaxSlot = socket.MaxSlot };          // FUN_14052b420(open count)
                for (int i = 0; i < socket.Gems.Count; i++) rec.Socket.Gems.Add(new SocketGem());
                equipItem.Record = rec;
                equipItem.MadeFromId = true;
            }
        }
        CreateItemInfoSlot(IngredientEquipName, equipItem, icon, flags);
        return board with
        {
            Lines = rows, Fee = FeeText(fee), Sale = SaleDesc(sale),
            EquipBinding = IngredientEquipName, EquipNeed = TakesEquipment(selected) ? need : 0, NoPieces = !TakesEquipment(selected), EquipCount = PickedText(),
        };
    }

    /// <summary>OnSelectItemResult (@0x140f81f00, op 3): the staged item found again (else invalid_target), its slot, playSelect
    /// {itemName, successProb, noSelect, the ingredients, the rows}, state 1, the ingredient equipment again, its selection
    /// cleared.</summary>
    void OnSelectItemResult(ItemSocketSystemPacket p)
    {
        selected = Owner.FindItem(p.ItemUid);
        if (selected == null) { Clear(); Error("s_itemsocketsystem_error_invalid_target"); return; }
        SetInfoSlotItem(SelectedName, selected);
        State = 1;
        selectedUid = selected.Uid;
        SetBoard(WithIngredients(new SocketBoard
        {
            Moment = SocketMoment.Chosen, Uid = selected.Uid, Binding = SelectedName, Name = ColoredName(selected),
            Chance = ClientFormat.Format(Owner.T("s_itemsocketsystem_success_prob"), p.Rate), Holes = SocketRows(selected),
        }));
        BuildIngredientEquips();
        ClearListSelection(ingredientControl);
    }

    /// <summary>OnUnlockResult (@0x140f82340, op 1): the server's socket and transfer go on the selected item
    /// (FUN_140629140 reads into it), its slot, the rows with the opened slot, playSuccess and the sound or playFail; state 2,
    /// both selections cleared, the item highlighted on success; a worn item marks the restore.</summary>
    void OnUnlockResult(ItemSocketSystemPacket p)
    {
        var item = p.Uid == selected?.Uid ? selected : Owner.FindItem(p.Uid);
        if (p.Valid && item?.Record != null)
        {
            if (p.Socket != null) item.Record.Socket = p.Socket;
            if (p.Transfer != null) item.Record.Transfer = p.Transfer;
        }
        // Of another item, or of a window closed since: only the item is brought up to date.
        if (Asked == null || item == null || item != selected || item.Record?.Socket == null) return;
        long highlight = p.Valid ? selected.Uid : 0;
        SetInfoSlotItem(SelectedName, selected);
        State = 2;
        picks.Clear();
        if (p.Valid) Owner.Sound(SuccessSound);
        SetBoard(new SocketBoard
        {
            Moment = p.Valid ? SocketMoment.Success : SocketMoment.Fail, Uid = selected.Uid, Binding = SelectedName, Name = ColoredName(selected),
            Holes = SocketRows(selected), Opening = p.Valid ? p.Slot : -1, NoPieces = !TakesEquipment(selected),
        });
        ClearListSelection(ingredientControl);
        ClearSourceSelection();
        SetHighlightUid(highlight);
        MarkRestoreIfWorn(selected.Uid);
    }

    /// <summary>FUN_140f826b0 (op 16): a GM (level 0x32) in state 1 gets the ingredient equipment and the counts again.</summary>
    void OnRefresh()
    {
        if (selected?.Data == null || Owner.GmLevel() < 0x32 || State != 1) return;
        BuildIngredientEquips();
        Recount();
    }

    /// <summary>UpdateIngredientEquipCount (@0x140f83170): two pieces: updateIngredientEquipCount(picked, need, text).</summary>
    void UpdateIngredientEquipCount()
    {
        if (ingredientControl == null && SelectedOverride == null) return;
        // A piece no longer marked in the movie's list is no longer put in.
        var rows = PickedRows();
        picks.RemoveAll(u => !rows.Contains((uint)IndexOf(ingredientEquips, u)));
        int need = NeedCount;
        if (need <= 1) return;
        int count = SelectedOverride != null ? SelectedOverride().Count : (int)Rt.ToUint32(Host.Invoke(ingredientControl, "getSelectedCount"));
        Invoke("updateIngredientEquipCount", count, need, GetIngredientCountText(count, need));
    }

    /// <summary>ClearSourceSelection (@0x140f82f90).</summary>
    void ClearSourceSelection()
    {
        FindItemByUid(selectedUid, sourceItems, out int index);
        ClearListSelection(sourceControl);
        if (index < 0) selectedUid = 0;
    }

    /// <summary>SetHighlightUid (@0x140f83060): the old item's slot loses "new", the new one gets it.</summary>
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

    public override void ItemUpdated(Item item)
    {
        if (Root == null || item == null) return;
        Renew(item, SourceName, sourceItems);
        Renew(item, EquipName, ingredientEquips);
    }

    public override void ItemAdded(Item item)
    {
        if (Root == null || item == null) return;
        if (item.Record?.Socket is { MaxSlot: > 0 } && ItemSocketScroll.CanUseSocket(item, Owner.Feature) && FindItemByUid(item.Uid, sourceItems, out _) == null)
            AddItemToBag(item, SourceName, sourceItems, sourceControl);
        if (State == 1 && Board.EquipNeed > 0 && CanBePiece(item) && FindItemByUid(item.Uid, ingredientEquips, out _) == null)
            AddItemToBag(item, EquipName, ingredientEquips, ingredientControl);
    }

    /// <summary>vfunc_3 of the item events (an item gone, not an update): it leaves the source and the ingredient lists.</summary>
    public override void ItemRemoved(Item item, bool updating)
    {
        if (Root == null || item == null || updating) return;
        if (Owner.FindItem(item.Uid) == null) Drop(item, SourceName, sourceItems, sourceControl);
        if (!Owner.InInventory(item.Uid)) Drop(item, EquipName, ingredientEquips, ingredientControl);
    }
}
