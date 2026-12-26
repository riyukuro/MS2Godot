using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// ItemSocketSystemPageGemStoneUpgrade (client/ms2/uiitemsocketsystemdialog.cpp, tab 0): the gems in the bag and in the sockets
/// of the equipment, a selected gem, its ingredients and the next tier. onIndexChangeSlot stages the gem (ItemSocketSystem mode 6,
/// the server answers op 7 with the success rate); onClickAction upgrades it (mode 4, op 5) or, after a result, starts again.
/// </summary>
public sealed class GemStoneUpgradePage : ItemSocketSystemPage
{
    public const string GemsName = "GemStoneUpgradePage_gems", SelectedName = "GemStoneUpgradePage_selectedSlot",
        IngredientsName = "GemStoneUpgradePage_ingredients", NextName = "GemStoneUpgradePage_nextSlot";
    public const string ButtonSound = "System_Gemstone_button_01", UpgradeSound = "System_Gemstone_Upgrade_01";

    /// <summary>A socketed gem: the gem item built from the socket, its equipment and the slot.</summary>
    public sealed record Socketed(Item Gem, Item Equip, int Slot);

    const string MaxNotice = "$s_itemsocketsystem_gemstoneupgrade_msg_maxlevel";

    readonly List<Item> gems = new();
    readonly List<Item> ingredients = new();
    readonly Dictionary<long, Socketed> equipped = new();
    Item selected, next;
    long selectedUid, highlightUid;
    object bag;
    /// <summary>m_state: 0 none, 1 a gem staged, 2 a result shown.</summary>
    public int State { get; private set; }
    public long SelectedUid => selectedUid;
    public IReadOnlyList<Item> Gems => gems;
    public IReadOnlyDictionary<long, Socketed> Equipped => equipped;

    GemstoneUpgradeTable Table => Model.Tables.GemstoneUpgrades;

    /// <summary>vfunc_7: m_gemStoneUpgradePage, the gem list, the bag, the debug buttons hidden (no debug mode here), the gem bag
    /// (0x415, 0x20) and the selected slot (0x405, 0x20), initData {bagId, selectedSlotId}, state 0, the item events.</summary>
    protected override void Init(object dialogRoot)
    {
        base.Init(dialogRoot);
        if (Root == null) return;
        BuildGems();
        CreateItemSlotBag(GemsName, gems, 0x415, 0x20);
        CreateItemInfoSlot(SelectedName, selected, 0x405, 0x20);
        State = 0;
        Present();
    }

    protected override string RootName => "m_gemStoneUpgradePage";

    protected override void Present()
    {
        if (Drawn != null) return;
        bag = Host.Child("m_itemBag", Root);
        foreach (var name in new[] { "m_debugBtnAction", "m_debugBtnFillIngredient", "m_debugBtnFillIngredientUnit" })
            if (Host.Child(name, Root) is { } b) Host.SetVisible(b, false);
        Invoke("initData", Host.Obj(("bagId", GemsName), ("selectedSlotId", SelectedName)));
        ClearListSelection(bag);
        if (Board.Moment != SocketMoment.Start) ToMovie(Board);
    }

    protected override void ToMovie(SocketBoard b)
    {
        switch (b.Moment)
        {
            case SocketMoment.Start: Invoke("playStart"); break;
            case SocketMoment.Success: Invoke("playSuccess", Host.Obj(("itemName", b.Name))); break;
            case SocketMoment.Fail: Invoke("playFail", Host.Obj()); break;
            case SocketMoment.Chosen when b.Notice.Length > 0:
                Invoke("playSelect", Host.Obj(("itemName", b.Name), ("maxLevelNotice", b.Notice)));
                break;
            default:
                var data = new List<(string, object)>
                {
                    ("itemName", b.Name), ("successProb", b.Chance), ("ingredient", RowObjects(b.Lines)), ("newItemName", b.OtherName),
                    ("newItemBinding", b.OtherBinding), ("saleDesc", b.Sale),
                };
                if (b.Fee.Length > 0) data.Add(("upgradeFee", b.Fee));
                Invoke("playSelect", Host.Obj(data.ToArray()));
                break;
        }
    }

    // ---- a drawn window ------------------------------------------------------------------------------------------------

    internal override string ButtonLabel => Label("$s_itemsocketsystem_gemstoneupgrade_btn_upgrade", "$s_itemsocketsystem_gemstoneupgrade_btn_restart");
    /// <summary>The button stays on for a gem of the last tier; <see cref="Upgrade"/> says why it cannot be improved.</summary>
    internal override bool ButtonOn => State is 1 or 2;
    internal override void PressButton() => OnCallback(ClickActionCall, null);
    internal override int ListCount => 1;
    internal override SocketList List(int list) =>
        new(GemsName, gems.Count, State == 1 ? IndexOf(gems, selectedUid) : -1, IndexOf(gems, highlightUid), 1, Array.Empty<int>());
    internal override void ChooseItem(int list, long uid) { if (IndexOf(gems, uid) is >= 0 and var i) StageGem(gems[i]); }

    /// <summary>The bag gem, or the equipment of the socketed one, is no longer there.</summary>
    protected override void DropGone()
    {
        if (State == 0 || selectedUid == 0 || Owner.FindItem(RecordOf(selectedUid)?.Equip?.Uid ?? selectedUid) != null) return;
        Clear();
    }

    /// <summary>vfunc_1 and vfunc_2: the base, then FUN_140f79210 (everything dropped); a page that waits for the answer to a
    /// payment keeps what it paid for.</summary>
    public override void Hide() { base.Hide(); if (!Owner.PaysOn(this)) Reset(); }
    public override void Close() { base.Close(); Reset(); }

    void Reset()
    {
        ClearIngredients();
        DestroyItemSlotBag(GemsName);
        DestroyItemInfoSlot(SelectedName);
        gems.Clear();
        equipped.Clear();
        selected = null;
        selectedUid = highlightUid = 0;
        bag = null;
        State = 0;
        Board = SocketBoard.Empty;
    }

    /// <summary>The selection cleared and playStart.</summary>
    void Clear()
    {
        ClearIngredients();
        selectedUid = 0;
        selected = null;
        State = 0;
        SetInfoSlotItem(SelectedName, null);
        ClearListSelection(bag);
        SetBoard(SocketBoard.Empty);
    }

    /// <summary>FUN_140f79430: the ingredients bag and the next slot dropped.</summary>
    void ClearIngredients()
    {
        DestroyItemSlotBag(IngredientsName);
        DestroyItemInfoSlot(NextName);
        ingredients.Clear();
        next = null;
    }

    /// <summary>FUN_140f75c50: the gem category's gemstones, then each socketed gem of the equipment (the inventory's categories 0
    /// and 1, and the worn layers 0 and 1 whose socket can be used and has open slots) as a bound gem item.</summary>
    void BuildGems()
    {
        gems.Clear();
        equipped.Clear();
        foreach (var it in Owner.InventoryItems(GemCategory))
            if (it?.Data is { IsGemstone: true }) gems.Add(it);
        var equips = new List<Item>();
        equips.AddRange(Owner.InventoryItems(0));
        equips.AddRange(Owner.InventoryItems(1));
        foreach (int layer in new[] { 0, 1 })
            foreach (var w in Owner.WornItems(layer))
                if (w?.Record?.Socket is { } s && ItemSocketScroll.CanUseSocket(w, Owner.Feature) && s.Gems.Count > 0 && s.MaxSlot > 0)
                    equips.Add(w);
        foreach (var equip in equips)
            foreach (var gem in GemsIn(equip)) gems.Add(gem);
    }

    /// <summary>The gems an equipment holds, each with its record.</summary>
    IEnumerable<Item> GemsIn(Item equip)
    {
        var socket = equip?.Record?.Socket;
        for (int slot = 0; slot < (socket?.Gems.Count ?? 0); slot++)
        {
            var info = socket.Gems[slot];
            if (info == null || info.GemId == 0) continue;
            var gem = CreateGemStoneItem(info, 0, true);
            if (gem == null) continue;
            equipped[gem.Uid] = new Socketed(gem, equip, slot);
            yield return gem;
        }
    }

    public override bool OnCallback(string name, object[] args)
    {
        if (Is(name, IndexChangeSlotCall))
        {
            int i = IntArg(args, 0);
            if (i >= 0 && i < gems.Count) StageGem(gems[i]);
            return true;
        }
        if (Is(name, ClickActionCall))
        {
            if (State == 1) Upgrade();
            else if (State == 2) Restart();
            return true;
        }
        return false;
    }

    /// <summary>vfunc_5: the input on, then op 7 (staged), 5 (the result), 16 (the ingredients again) and 18 (the error).</summary>
    public override void OnPacket(ItemSocketSystemPacket p)
    {
        if (Root == null) return;
        SetInput(true);
        switch (p.Op)
        {
            case ItemSocketSystemOp.StageGemUpgradeResult when Asked != null: OnStaged(p); break;
            case ItemSocketSystemOp.GemUpgradeResult: OnResult(p); break;
            case ItemSocketSystemOp.Refresh: OnRefresh(); break;
            case ItemSocketSystemOp.Error: OnError(p); break;
        }
    }

    /// <summary>FUN_140f79e10: the record's equipment is the owner and still holds the gem in its slot (true without a record or a
    /// socket).</summary>
    bool CheckRecord(Socketed rec, Item owner)
    {
        var socket = owner?.Record?.Socket;
        if (socket == null || rec == null || rec.Equip == null || rec.Gem == null) return true;
        if (rec.Equip.Uid != owner.Uid) { Error("s_itemsocketsystem_error_invalid_target"); return false; }
        int id = rec.Slot >= 0 && rec.Slot < socket.Gems.Count ? socket.Gems[rec.Slot]?.GemId ?? 0 : 0;
        if (id != rec.Gem.ItemId) { Error("s_itemsocketsystem_error_invalid_target"); return false; }
        return true;
    }

    Socketed RecordOf(long uid) => equipped.TryGetValue(uid, out var r) ? r : null;

    /// <summary>FUN_140f764b0: the gem's owner (its equipment, or the gem in the bag); a last-tier gem only shows its max notice,
    /// else ItemSocketSystem mode 6 stages it (the equipment's uid and slot for a socketed gem, 0 and 0xff for a bag gem), the
    /// input off until the answer.</summary>
    public void StageGem(Item item)
    {
        if (item == null) return;
        long uid = item.Uid;
        var rec = RecordOf(uid);
        long target = rec?.Equip?.Uid ?? uid;
        var owner = Owner.FindItem(target);
        if (owner == null) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        if (!CheckRecord(rec, owner)) return;
        var row = Table.Find(item.ItemId);
        if (row == null) return;
        Owner.Sound(ButtonSound);
        if (Table.IsLastTier(row)) { SelectMax(item); return; }
        if (Owner.Ask(this, new ItemSocketGemUpgradeRequest(true, rec != null ? owner.Uid : 0, rec != null ? (byte)rec.Slot : (byte)0xff, uid),
            ItemSocketSystemOp.StageGemUpgrade, uid, rec != null ? owner.Uid : 0, rec?.Slot ?? -1)) SetInput(false);
    }

    /// <summary>FUN_140f77360: a last-tier gem selected: playSelect {itemName, maxLevelNotice}, state 1.</summary>
    void SelectMax(Item item)
    {
        ClearIngredients();
        selected = item;
        SetInfoSlotItem(SelectedName, item);
        State = 1;
        selectedUid = item.Uid;
        SetBoard(new SocketBoard { Moment = SocketMoment.Chosen, Uid = selectedUid, Binding = SelectedName, Name = ColoredName(item), Notice = MaxNotice });
    }

    /// <summary>OnSelectItemResult (op 7): the staged gem (a socketed one by its record), its success rate, the ingredients and the
    /// next tier; playSelect, state 1.</summary>
    void OnStaged(ItemSocketSystemPacket p)
    {
        bool valid = p.Uid > 0 && (sbyte)p.Slot >= 0;
        var item = Owner.FindItem(valid ? p.Uid : p.ItemUid);
        if (valid) selected = RecordOf(p.ItemUid) is { Equip: not null, Gem: not null } rec ? rec.Gem : item;
        else selected = item;
        if (selected == null) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        SetInfoSlotItem(SelectedName, selected);
        State = 1;
        selectedUid = valid ? p.ItemUid : selected.Uid;
        SetBoard(FillIngredients(new SocketBoard
        {
            Moment = SocketMoment.Chosen, Uid = selectedUid, Binding = SelectedName, Name = ColoredName(selected),
            Chance = ClientFormat.Format(Owner.T("s_itemsocketsystem_success_prob"), p.Rate),
        }));
    }

    /// <summary>FUN_140f77950: the sale (:1933-1940), the ingredient rows with it, the next tier's slot and name, the fee and the
    /// sale text (:1955-1965: s_itemsocketsystem_gemstoneupgrade_sale_desc for the game rule's rate, ..._sa_sale_desc for the
    /// ability's, with rate * 0.01).</summary>
    SocketBoard FillIngredients(SocketBoard board)
    {
        ClearIngredients();
        var row = Table.Find(selected.ItemId);
        if (row == null) return board;
        var sale = GemStoneUpgradeSale(row.Mask);
        var rows = BuildIngredientRows(IngredientsName, row.Ingredients, row.IngredientCounts, ingredients, selected, out long fee, sale);
        next = CreateItemFromSource(row.NextItemId, 0, false, selected);
        CreateItemInfoSlot(NextName, next, 0x405, 0x20);
        return board with { Lines = rows, OtherName = ColoredName(next), OtherBinding = NextName, Fee = FeeText(fee), Sale = SaleDesc(sale) };
    }

    string FeeText(long fee) => fee != 0 ? ClientFormat.Format(Owner.T("s_itemenchant_fee"), AchieveTexts.Group(fee)) : "";

    /// <summary>FUN_140f76970: the checks (owner, record, max tier, each ingredient: a missing meso-tag one adds its fee, another
    /// lack is lack_price; the meso covers the fee), then ItemSocketSystem mode 4.</summary>
    void Upgrade()
    {
        if (selected == null) return;
        var rec = RecordOf(selectedUid);
        long target = rec?.Equip?.Uid ?? selectedUid;
        var owner = Owner.FindItem(target);
        if (owner == null) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        if (!CheckRecord(rec, owner)) return;
        var row = Table.Find(selected.ItemId);
        if (row == null || Table.IsLastTier(row)) { Error("s_itemsocketsystem_error_gemstone_maxlevel"); return; }
        var sale = GemStoneUpgradeSale(row.Mask);           // :1810-1815
        long fee = 0;
        foreach (var ing in ingredients)
        {
            int need = NeededCount((int)ing.Count, sale), have = GetOwnedItemCount(ing, selected);
            if (have >= need) continue;
            if (IsMesoTag(ing)) { fee += (long)(need - have) * FeePerUnit; continue; }
            Error("s_itemsocketsystem_error_lack_price");
            return;
        }
        if (Owner.Meso() < fee) { Error("s_itemsocketsystem_error_lack_price"); return; }
        if (Owner.Ask(this, new ItemSocketGemUpgradeRequest(false, rec != null ? owner.Uid : 0, rec != null ? (byte)rec.Slot : (byte)0xff, selectedUid),
            ItemSocketSystemOp.GemUpgrade, selectedUid, rec != null ? owner.Uid : 0, rec?.Slot ?? -1, pays: true, makes: row.NextItemId)) SetInput(false);
    }

    /// <summary>FUN_140f770b0 (state 2): a gem that can go on keeps its selection; else the selection cleared and playStart.</summary>
    void Restart()
    {
        var rec = RecordOf(selectedUid);
        long uid = selectedUid;
        int id = 0;
        if (rec is { Equip: not null, Gem: not null }) { uid = rec.Equip.Uid; id = rec.Gem.ItemId; }
        var owner = Owner.FindItem(uid);
        if (owner != null)
        {
            if (owner.Data is { IsGemstone: true }) id = owner.ItemId;
            if (Table.Find(id) is { } row && !Table.IsLastTier(row)) { ChooseAgain(); return; }
        }
        Clear();
    }

    /// <summary>FUN_140f787a0 (op 5): the gem's socket set (a socketed gem) or the bag gem taken; playSuccess with the upgrade sound
    /// or playFail; the list's gem replaced by the new tier and highlighted; a worn item marks the restore; state 2.</summary>
    void OnResult(ItemSocketSystemPacket p)
    {
        bool valid = p.Uid > 0 && (sbyte)p.Slot >= 0;
        // The gem that was sent in is the one upgraded, also when the answer leaves the slot at 0.
        byte slot = Asked is { Slot: >= 0 } sent ? (byte)sent.Slot : p.Slot;
        long uid = valid ? p.Uid : p.ItemUid;
        var item = Owner.FindItem(uid);
        bool restore = item != null && !Owner.InInventory(uid);
        long resultUid = 0;
        if (item != null)
        {
            if (!valid) { selected = item; resultUid = item.Uid; }
            else
            {
                // if (!item->GetSocket()->SetGemInfo(slot, info)) return;  (CItemSocket::SetGemInfo, itemsocket.cpp:532)
                if (item.Record?.Socket is not { } socket || !socket.SetGemInfo(slot, p.Gem)) return;
            }
        }
        if (Asked == null) return;                           // of a window closed since: only the socket is brought up to date
        if (resultUid == 0) selected = CreateGemStoneItem(p.Gem, p.Grade, false);
        if (selected == null) return;
        selectedUid = selected.Uid;
        if (p.Success) Owner.Sound(UpgradeSound); else resultUid = 0;
        SetInfoSlotItem(SelectedName, selected);
        if (valid)
        {
            var found = FindItemByUid(p.ItemUid, gems, out int index);
            var upgraded = found;
            if (found != null && index >= 0 && p.Success)
            {
                upgraded = CreateGemStoneItem(p.Gem, p.Grade, true);
                if (upgraded != null)
                {
                    var old = RecordOf(found.Uid);
                    equipped.Remove(found.Uid);
                    gems[index] = upgraded;
                    if (old != null) equipped[upgraded.Uid] = old with { Gem = upgraded };
                    resultUid = upgraded.Uid;
                    RefreshInfoSlot(Idx(GemsName, index));
                }
            }
            if (upgraded != null) selectedUid = upgraded.Uid;
            if (p.Success && restore) SetRestoreInventory();
        }
        State = 2;
        SetBoard(new SocketBoard
        {
            Moment = p.Success ? SocketMoment.Success : SocketMoment.Fail, Uid = selectedUid, Binding = SelectedName, Name = ColoredName(selected),
        });
        ClearSelectionIfMissing();
        SetHighlightUid(resultUid);
    }

    /// <summary>FUN_140f78f30 (op 16, a GM fill): the ingredient counts again with the sale (:2088-2094).</summary>
    void OnRefresh()
    {
        if (selected == null || Owner.GmLevel() < 0x32) return;
        State = 1;
        Recount();
    }

    protected override void Recount()
    {
        if (State != 1 || selected == null || ingredients.Count == 0 || Table.Find(selected.ItemId) is not { } row) return;
        long fee = UpdateIngredientCounts(IngredientsName, ingredients, selected, GemStoneUpgradeSale(row.Mask));
        SetFee(Board with { Fee = FeeText(fee) });
    }

    /// <summary>The fee and the sale of a gem that is already shown: a movie takes them in their fields.</summary>
    void SetFee(SocketBoard board)
    {
        Board = board;
        if (Drawn != null) { Shown?.Show(board, false); return; }
        if (Host.Child("m_content", Root) is not { } content) return;
        if (Host.Child("m_saleDesc", content) is { } desc) Host.Set(desc, "htmlText", board.Sale);
        if (Host.Child("m_upgradeFee", content) is { } fee) Host.Set(fee, "htmlText", board.Fee);
    }

    /// <summary>OnGameEventChanged (@0x140f7a440): a "SaleGemStoneUpgrade" change with a gem staged (state 1) runs FUN_140f78110
    /// (:1969-2000): the ingredient counts again with the sale, m_content.m_saleDesc (s_itemsocketsystem_gemstoneupgrade_sale_desc
    /// with rate * 0.01 while a sale is on, else empty) and the fee (s_itemenchant_fee). The exe finds m_upgradeFee but writes the
    /// fee text into m_saleDesc, over the sale text it just set (:1993-1997); here the fee goes to m_upgradeFee and the sale text
    /// stays.</summary>
    public void OnGameEventChanged(string eventName)
    {
        if (Root == null || State != 1 || selected == null || eventName != "SaleGemStoneUpgrade") return;
        var row = Table.Find(selected.ItemId);
        if (row == null) return;
        var sale = GemStoneUpgradeSale(row.Mask);
        long fee = UpdateIngredientCounts(IngredientsName, ingredients, selected, sale);
        SetFee(Board with
        {
            Sale = sale.Enabled != 0 ? ClientFormat.Format(Owner.T("s_itemsocketsystem_gemstoneupgrade_sale_desc"), sale.Rate * 0.01f) : "",
            Fee = ClientFormat.Format(Owner.T("s_itemenchant_fee"), AchieveTexts.Group(fee)),
        });
    }

    /// <summary>After a result the same gem is taken again, which asks for the next price: in the movie by the list's selection.</summary>
    void ChooseAgain()
    {
        if (Drawn != null) { if (IndexOf(gems, selectedUid) is >= 0 and var i) StageGem(gems[i]); else Clear(); }
        else SyncBagSelection();
    }

    void ClearSelectionIfMissing()
    {
        FindItemByUid(selectedUid, gems, out int index);
        ClearListSelection(bag);
        if (index < 0) selectedUid = 0;
    }

    void SyncBagSelection()
    {
        FindItemByUid(selectedUid, gems, out int index);
        if (index < 0) { ClearListSelection(bag); selectedUid = 0; return; }
        if (bag == null) return;
        if (Host.Get(bag, "selectedIndex") is var cur && cur != null && (int)Ms2.Avm2.Rt.ToInt32(cur) == index) return;
        Host.Set(bag, "selectedIndex", index);
        Host.Invoke(bag, "validateNow");
    }

    void SetHighlightUid(long uid)
    {
        if (highlightUid != uid && highlightUid != 0)
        {
            FindItemByUid(highlightUid, gems, out int oldIndex);
            if (oldIndex >= 0) SetSlotNew(oldIndex, false);
        }
        if (uid != 0)
        {
            FindItemByUid(uid, gems, out int index);
            if (index >= 0) SetSlotNew(index, true);
        }
        highlightUid = uid;
    }

    // ---- the item events (gemstones only) -----------------------------------------------------------------------------

    public override void ItemAdded(Item item)
    {
        if (Root == null || item?.Data == null) return;
        if (!item.Data.IsGemstone)
        {
            // Equipment brings its gems along.
            if (gems.Exists(g => g != null && RecordOf(g.Uid)?.Equip?.Uid == item.Uid)) return;
            foreach (var gem in GemsIn(item)) AddItemToBag(gem, GemsName, gems, bag);
            return;
        }
        if (FindItemByUid(item.Uid, gems, out _) != null) return;
        AddItemToBag(item, GemsName, gems, bag);
    }

    public override void ItemRemoved(Item item, bool updating)
    {
        if (Root == null || updating || item == null) return;
        if (item.Data is not { IsGemstone: true })
        {
            // Equipment that is gone takes its gems along.
            if (Owner.FindItem(item.Uid) != null) return;
            for (int i = gems.Count - 1; i >= 0; i--)
                if (gems[i] is { } gem && RecordOf(gem.Uid)?.Equip?.Uid == item.Uid) RemoveItemAt(i, GemsName, gems, bag);
            return;
        }
        if (FindItemByUid(item.Uid, gems, out int index) == null) return;
        RemoveItemAt(index, GemsName, gems, bag);
    }

    public override void ItemUpdated(Item item)
    {
        if (Root == null || item?.Data is not { IsGemstone: true }) return;
        if (FindItemByUid(item.Uid, gems, out int index) == null) return;
        gems[index] = item;
        RefreshInfoSlot(Idx(GemsName, index));
    }

    /// <summary>FUN_140f79ad0: a socketed gem's slot marks its equipment, itemEquip for a worn one, itemEquip2 for one in the bag.</summary>
    protected override void SlotExtras(string name, Item item, List<(string, object)> slot)
    {
        // The two large slots get no count from the client, and the movie then writes a 1 beside a gemstone.
        if (name is SelectedName or NextName && item?.Data?.IsGemstone == true && !slot.Exists(static m => m.Item1 == "itemCount")) slot.Add(("itemCount", "1"));
        if (item == null || RecordOf(item.Uid) is not { Equip: { } equip }) return;
        slot.Add(Owner.InInventory(equip.Uid) ? ("itemEquip2", 1) : ("itemEquip", 1));
    }

    /// <summary>FUN_140f79c50: a socketed gem's tooltip compares its equipment with it.</summary>
    protected override bool FillTooltip(string name, Item item, ItemTooltip tip) =>
        item != null && RecordOf(item.Uid) is { Equip: { } equip } && tip.FillCompare(equip, item);
}
