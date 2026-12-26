using System.Globalization;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// GemStoneSwapPage (client/ms2/unit_140c47c80_gemstoneswappage.cpp, tab 4): the gems of one item move to an item of the same
/// kind and socket shape whose slots are empty. The client takes each gem off the source (ItemSocketSystem mode 10) and, on the
/// server's op 11 for the source, puts the gem it got back into the same slot of the target (mode 8); the target's gems show
/// after the server's op 9 for it. Nothing moves on the client's own say.
/// </summary>
public sealed class GemStoneSwapPage : ItemSocketSystemPage
{
    public const string SourceName = "GemStoneSwapPage_slots0", TargetName = "GemStoneSwapPage_slots1";
    public const string SourceGemPrefix = "GemStoneSwapPage_source_gemstone", DestGemPrefix = "GemStoneSwapPage_dest_gemstone";
    public const string SelectSourceCall = Slot0Call, SelectTargetCall = Slot1Call;
    const int GemSlotCount = 4;

    readonly List<Item> sourceItems = new();
    readonly List<Item> targetItems = new();
    /// <summary>The gem slots shown for the source and the target (GemStoneSlot records by slot name).</summary>
    readonly Dictionary<string, GemStoneManagePage.SocketRecord> gemSlots = new();
    /// <summary>ItemSlotBinder (itemslotbinder.cpp) owned by the page: "{owner}_{n}" info slots (0x11, 0x800).</summary>
    readonly HashSet<string> bound = new();
    int bindCounter;
    long sourceUid, targetUid;
    /// <summary>The gems of a swap under way: the gem of each socket asked off, the gem items that came into the bag since, and how
    /// many sit on the target.</summary>
    readonly Dictionary<int, int> taking = new();
    readonly List<Item> returned = new();
    int moved;
    bool swapping;

    public long SourceUid => sourceUid;
    public long TargetUid => targetUid;
    public IReadOnlyList<Item> SourceItems => sourceItems;
    public IReadOnlyList<Item> TargetItems => targetItems;
    public GemStoneManagePage.SocketRecord GemSlot(string name) => gemSlots.TryGetValue(name, out var r) ? r : null;

    protected override string RootName => "m_gemStoneSwapPage";

    /// <summary>vfunc_7: m_gemStoneSwapPage, the source items and both bags, initData {bagId0, bagId1}.</summary>
    protected override void Init(object dialogRoot)
    {
        base.Init(dialogRoot);
        if (Root == null) return;
        RefreshSourceItems();
        Present();
    }

    protected override void Present()
    {
        if (Drawn != null) return;
        Invoke("initData", Host.Obj(("bagId0", SourceName), ("bagId1", TargetName)));
        if (Board.Source == null) return;
        Invoke("select", true, SideObject(Board.Source));
        if (Board.Dest != null) Invoke("select", false, SideObject(Board.Dest));
    }

    protected override void ToMovie(SocketBoard b)
    {
        if (b.Moment == SocketMoment.Success) Invoke("update", Host.Obj(("source", SideObject(b.Source)), ("dest", SideObject(b.Dest))));
        else if (b.Source == null) Invoke("retry");
        else Invoke("select", b.Dest == null, SideObject(b.Dest ?? b.Source));
    }

    object SideObject(SocketSide side) =>
        Host.Obj(("binding", side.Binding), ("itemName", side.Name), ("gemstones", side.Holes.Select(h => (object)h.Binding).ToList()));

    // ---- the drawn window --------------------------------------------------------------------------------------------------

    internal override int ListCount => 2;
    internal override SocketList List(int list) => list == 0
        ? new(SourceName, sourceItems.Count, IndexOf(sourceItems, sourceUid), -1, 1, Array.Empty<int>())
        : new(TargetName, targetItems.Count, IndexOf(targetItems, targetUid), -1, 1, Array.Empty<int>());

    internal override void ChooseItem(int list, long uid)
    {
        // The lists still hold what a finished swap changed.
        if (Board.Moment == SocketMoment.Success) OnRetry();
        if (list == 0) SelectSourceItem(IndexOf(sourceItems, uid)); else SelectTargetItem(IndexOf(targetItems, uid));
    }

    internal override string ButtonLabel => Label("$s_itemsocketsystem_gemstoneswap_btn", "$s_itemsocketsystem_gemstoneswap_retry_btn");
    internal override bool ButtonOn => Board.Moment == SocketMoment.Success || sourceUid != 0 && targetUid != 0;
    internal override void PressButton() { if (Board.Moment == SocketMoment.Success) OnRetry(); else AskSwap(); }

    /// <summary>Without its source the page starts again; without its target the source stays.</summary>
    protected override void DropGone()
    {
        if (sourceUid != 0 && Owner.FindItem(sourceUid) == null) OnRetry();
        else if (targetUid != 0 && Owner.FindItem(targetUid) == null)
        {
            if (Board.Moment == SocketMoment.Success) OnRetry(); else SelectSourceItem(IndexOf(sourceItems, sourceUid));
        }
    }

    /// <summary>vfunc_1 and vfunc_2: the base, then FUN_140c49110.</summary>
    public override void Hide() { base.Hide(); if (!Owner.PaysOn(this)) Reset(); }
    public override void Close() { base.Close(); Reset(); }

    /// <summary>FUN_140c49110: both bags, the binder's slots and the 4 + 4 gem slots dropped, no selection.</summary>
    void Reset()
    {
        DestroyItemSlotBag(SourceName);
        DestroyItemSlotBag(TargetName);
        ClearBinder();
        sourceItems.Clear(); targetItems.Clear();
        sourceUid = targetUid = 0;
        DestroyGemSlots(SourceGemPrefix);
        DestroyGemSlots(DestGemPrefix);
        StopSwap();
    }

    void StopSwap()
    {
        taking.Clear();
        returned.Clear();
        moved = 0;
        swapping = false;
    }

    /// <summary>ItemSlotBinder::BindItem: a new info slot "{owner}_{n}" (0x11, 0x800) for the item; no item → "".</summary>
    string BindItem(Item item)
    {
        if (item == null) return "";
        string name = SourceName + "_" + (++bindCounter).ToString(CultureInfo.InvariantCulture);
        CreateItemInfoSlot(name, item, 0x11, 0x800);
        bound.Add(name);
        return name;
    }

    /// <summary>FUN_140d43990: every slot the binder made dropped.</summary>
    void ClearBinder()
    {
        foreach (var name in bound) DestroyItemInfoSlot(name);
        bound.Clear();
    }

    void DestroyGemSlots(string prefix)
    {
        for (int i = 0; i < GemSlotCount; i++)
        {
            string name = prefix + i.ToString(CultureInfo.InvariantCulture);
            if (gemSlots.Remove(name)) Model?.UnregisterBinding(name);
            DestroyItemInfoSlot(name);
        }
    }

    /// <summary>FUN_140222ce0: the item kind (skin 8, weapon 1, armor 2, accessory 4, else 0xf; no data 0).</summary>
    public static int ItemKind(ItemData d, ItemModelTable models)
    {
        if (d == null) return 0;
        if (d.HasSkinType) return 8;
        if (WornEquipment.IsWeapon(d, models)) return 1;                                       // FUN_14053d2f0
        if (d.EquipSubtype is (>= 0xd and <= 0x11) or 0x16) return 2;                         // FUN_14053d600
        if (d.EquipSubtype is 0xc or (>= 0x12 and <= 0x15)) return 4;                         // FUN_14053d5c0
        return 0xf;
    }

    static bool HasAnyGem(ItemSocket s) => s.Gems.Any(g => g != null && g.GemId != 0);

    /// <summary>The source test: usable sockets, slots, an open one and a gem in one.</summary>
    public bool CanBeSource(Item item) =>
        item?.Data != null && item.Record?.Socket is { MaxSlot: > 0 } s && ItemSocketScroll.CanUseSocket(item, Owner.Feature)
        && s.Gems.Count > 0 && HasAnyGem(s);

    /// <summary>FUN_140c4a760: the same kind, both with sockets of the same size and open count, the target without a gem.</summary>
    public bool Matches(Item source, Item target)
    {
        if (source?.Data == null || target?.Data == null) return false;
        if (ItemKind(source.Data, Model.Tables.ItemModels) != ItemKind(target.Data, Model.Tables.ItemModels)) return false;
        if (source.Record?.Socket is not { } a || target.Record?.Socket is not { } b) return false;
        return a.MaxSlot == b.MaxSlot && a.Gems.Count == b.Gems.Count && !HasAnyGem(b);
    }

    /// <summary>FUN_140c4a9a0: the inventory's categories 0 and 1 and the worn layers 0 and 1.</summary>
    IEnumerable<Item> Candidates()
    {
        foreach (int cat in new[] { 0, 1 })
            foreach (var it in Owner.InventoryItems(cat)) if (it != null) yield return it;
        foreach (int layer in new[] { 0, 1 })
            foreach (var it in Owner.WornItems(layer)) if (it != null) yield return it;
    }

    /// <summary>RefreshSourceItems: both lists cleared, the sources, both bags (0x415, 0x20).</summary>
    void RefreshSourceItems()
    {
        sourceItems.Clear();
        targetItems.Clear();
        foreach (var it in Candidates()) if (CanBeSource(it)) sourceItems.Add(it);
        CreateItemSlotBag(SourceName, sourceItems, 0x415, 0x20);
        CreateItemSlotBag(TargetName, targetItems, 0x415, 0x20);
    }

    /// <summary>FUN_140c4a2b0: the items with a socket that match the source; the target bag made again.</summary>
    void RefreshTargetItems(Item source)
    {
        targetItems.Clear();
        foreach (var it in Candidates())
            if (it.Record?.Socket != null && it.Uid != source.Uid && Matches(source, it)) targetItems.Add(it);
        CreateItemSlotBag(TargetName, targetItems, 0x415, 0x20);
    }

    /// <summary>UpdateItemSlot (both bags' slot callback): itemEquip for a worn item, itemSeal without an open slot.</summary>
    protected override void SlotExtras(string name, Item item, List<(string, object)> slot)
    {
        var socket = item.Record?.Socket;
        bool seal = socket != null && socket.Gems.Count == 0;
        if (!Owner.InInventory(item.Uid)) slot.Add(("itemEquip", 1));
        slot.Add(("itemSeal", seal));
    }

    /// <summary>vfunc_3: the base, then onIndexChangeSlot0, onIndexChangeSlot1, onGemstoneSwap and onRetry.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (Is(name, SelectSourceCall)) { SelectSourceItem(IntArg(args, 0)); return true; }
        if (Is(name, SelectTargetCall)) { SelectTargetItem(IntArg(args, 0)); return true; }
        if (Is(name, SwapCall)) { AskSwap(); return true; }
        if (Is(name, RetryCall)) { OnRetry(); return true; }
        return false;
    }

    /// <summary>vfunc_5: op 9 for the target shows both items again; op 11 for the source puts the gem it returned into the same
    /// slot of the target (FUN_140628840). A refusal is shown (the exe says nothing), and what is left of the swap goes on.</summary>
    public override void OnPacket(ItemSocketSystemPacket p)
    {
        if (Root == null) return;
        SetInput(true);
        switch (p.Op)
        {
            case ItemSocketSystemOp.EquipGemResult:
                if (p.Uid == targetUid && targetUid != 0) { moved++; Moved(); return; }
                break;
            case ItemSocketSystemOp.UnequipGemResult:
                if (p.Uid == sourceUid && sourceUid != 0 && targetUid != 0 && swapping) PutOn(p);
                break;
            case ItemSocketSystemOp.Error: OnError(p); break;
        }
        // The last answer moved nothing: what did move is the result.
        if (swapping && !Owner.PaysOn(this)) { if (moved > 0) Moved(); else { StopSwap(); ShowSides(); } }
    }

    /// <summary>The gem that came off goes on the target. A server that does not name it has put it in the bag just before.</summary>
    void PutOn(ItemSocketSystemPacket p)
    {
        taking.Remove(p.Slot, out int gemId);
        var gem = p.ItemUid != 0 ? Owner.FindItem(p.ItemUid)
            : returned.Find(g => g.ItemId == gemId) ?? Owner.InventoryItems(GemCategory).FirstOrDefault(g => g != null && g.ItemId == gemId);
        if (gem == null || !Owner.InInventory(gem.Uid)) return;
        returned.RemoveAll(g => g.Uid == gem.Uid);
        Owner.Ask(this, new ItemSocketEquipGemRequest(targetUid, gem.Uid, p.Slot), ItemSocketSystemOp.EquipGem, targetUid, gem.Uid, p.Slot, pays: true, more: true);
    }

    /// <summary>vfunc_6 (the page tick, run here when the server's op 9 lands): the binder cleared, update {source, dest}
    /// each with its binding, name and gem slots. A drawn window plays its film once, after the last gem.</summary>
    void Moved()
    {
        bool last = !Owner.PaysOn(this);
        if (last) StopSwap();
        if (last || Drawn == null) SetBoard(Sides(SocketMoment.Success)); else ShowSides();
    }

    void ShowSides()
    {
        Board = Sides(SocketMoment.Chosen);
        Shown?.Show(Board, false);
    }

    SocketBoard Sides(SocketMoment moment)
    {
        ClearBinder();
        return new SocketBoard
        {
            Moment = moment, Uid = sourceUid, Source = Side(Owner.FindItem(sourceUid), sourceUid, SourceGemPrefix),
            Dest = Side(Owner.FindItem(targetUid), targetUid, DestGemPrefix),
        };
    }

    SocketSide Side(Item item, long uid, string prefix) =>
        new(uid, BindItem(item), item != null ? Model.Tables.ItemName(item.ItemId) : "", BuildGemSlots(item, prefix));

    /// <summary>SelectSourceItem: the item, no target, the binder cleared, the targets, select(true, {binding, itemName,
    /// gemstones}).</summary>
    public void SelectSourceItem(int index)
    {
        if (index < 0 || index >= sourceItems.Count) return;
        var item = sourceItems[index];
        sourceUid = item.Uid;
        targetUid = 0;
        ClearBinder();
        RefreshTargetItems(item);
        DestroyGemSlots(DestGemPrefix);
        SetBoard(new SocketBoard { Moment = SocketMoment.Chosen, Uid = item.Uid, Source = Side(item, item.Uid, SourceGemPrefix) });
    }

    /// <summary>SelectTargetItem: the same for the target, select(false, ...).</summary>
    public void SelectTargetItem(int index)
    {
        if (index < 0 || index >= targetItems.Count || Board.Source == null) return;
        var item = targetItems[index];
        targetUid = item.Uid;
        SetBoard(Board with { Moment = SocketMoment.Chosen, Dest = Side(item, item.Uid, DestGemPrefix) });
    }

    /// <summary>OnRetry: the sources again, the binder cleared, no selection, the gem slots dropped, retry.</summary>
    void OnRetry()
    {
        RefreshSourceItems();
        ClearBinder();
        sourceUid = targetUid = 0;
        DestroyGemSlots(SourceGemPrefix);
        DestroyGemSlots(DestGemPrefix);
        StopSwap();
        SetBoard(SocketBoard.Empty);
    }

    /// <summary>FUN_140c49990: a GemStoneSlot per open slot (its gem, not bound) and per locked slot, named prefix + index
    /// (0x415, 0x20); the names.</summary>
    IReadOnlyList<SocketHole> BuildGemSlots(Item item, string prefix)
    {
        DestroyGemSlots(prefix);
        var names = new List<SocketHole>();
        if (item?.Record?.Socket is not { } socket) return names;
        int open = socket.Gems.Count;
        for (int i = 0; i < open && i < GemSlotCount; i++)
        {
            var info = socket.Gems[i];
            var gem = info != null && info.GemId != 0 ? CreateGemStoneItem(info, 0, false) : null;
            names.Add(AddGemSlot(prefix + i.ToString(CultureInfo.InvariantCulture), new GemStoneManagePage.SocketRecord { Gem = gem }));
        }
        int locked = ItemSocketScroll.LockedSlotCount(socket);
        for (int j = 0; j < locked && open + j < GemSlotCount; j++)
            names.Add(AddGemSlot(prefix + (open + j).ToString(CultureInfo.InvariantCulture), new GemStoneManagePage.SocketRecord { Locked = true }));
        return names;
    }

    SocketHole AddGemSlot(string name, GemStoneManagePage.SocketRecord record)
    {
        gemSlots[name] = record;
        CreateItemInfoSlot(name, record.Gem, 0x415, 0x20);
        return new(name, record.Locked, GemSlotText(record));
    }

    string GemSlotText(GemStoneManagePage.SocketRecord record) =>
        record.Gem != null ? new ItemTooltip(Model, 0x20).GemOptionText(record.Gem.Data)
        : record.Locked ? "$s_itemsocketsystem_gemstonemanage_msg_socket_lock" : "$s_itemsocketsystem_gemstonemanage_msg_socket_empty";

    /// <summary>onGemstoneSwap: the source found; the price covered → the yes/no ask (yes: FUN_140c48df0), else the
    /// lack_price box with the missing cost.</summary>
    void AskSwap()
    {
        long from = sourceUid, to = targetUid;
        var source = Owner.FindItem(from);
        if (source == null || Owner.Waits != BoardWait.None) return;
        if (GetSwapPriceText(source, out string text))
        {
            var box = MessageBoxQueue.CreateWithCallback(text, 1, (button, _) =>
            {
                if (button == 0) DoSwap(from, to, text);
                return true;
            });
            Owner.Question(box);
        }
        else Owner.ShowBox(MessageBoxQueue.CreateWithCallback(ClientFormat.Format(Owner.T("s_itemsocketsystem_error_swap_lack_price"), text), 0, null));
    }

    /// <summary>FUN_140c48df0: both found and matched, every open slot with a gem taken off the source (FUN_140628b70). The pair and
    /// the price are the ones the question named.</summary>
    void DoSwap(long from, long to, string price)
    {
        if (Owner.IsClosed || Owner.Waits != BoardWait.None || from != sourceUid || to != targetUid) return;
        var source = Owner.FindItem(from);
        var target = Owner.FindItem(to);
        if (source == null || target == null || !Matches(source, target)) return;
        if (!GetSwapPriceText(source, out string now) || now != price) { AskSwap(); return; }
        StopSwap();
        swapping = true;
        var gems = source.Record.Socket.Gems;
        for (int i = 0; i < gems.Count; i++)
        {
            if (gems[i] == null || gems[i].GemId == 0) continue;
            taking[i] = gems[i].GemId;
            Owner.Ask(this, new ItemSocketUnequipGemRequest(from, (byte)i, 0), ItemSocketSystemOp.UnequipGem, from, slot: i, pays: true, more: true);
        }
        SetInput(!Owner.PaysOn(this));
    }

    // ---- the item events ---------------------------------------------------------------------------------------------------

    public override void ItemUpdated(Item item)
    {
        if (Root == null || item == null) return;
        Renew(item, SourceName, sourceItems);
        Renew(item, TargetName, targetItems);
    }

    public override void ItemAdded(Item item)
    {
        if (Root == null || item == null) return;
        if (swapping && taking.ContainsValue(item.ItemId)) returned.Add(item);
        if (Board.Moment == SocketMoment.Success) return;
        if (CanBeSource(item) && FindItemByUid(item.Uid, sourceItems, out _) == null) AddItemToBag(item, SourceName, sourceItems, BagControl(0));
        if (item.Uid != sourceUid && Owner.FindItem(sourceUid) is { } source && Matches(source, item) && FindItemByUid(item.Uid, targetItems, out _) == null)
            AddItemToBag(item, TargetName, targetItems, BagControl(1));
    }

    public override void ItemRemoved(Item item, bool updating)
    {
        if (Root == null || item == null || updating || Owner.FindItem(item.Uid) != null) return;
        Drop(item, SourceName, sourceItems, BagControl(0));
        Drop(item, TargetName, targetItems, BagControl(1));
    }

    object BagControl(int list) =>
        Drawn == null && Host.Child(list == 0 ? "m_slots0" : "m_slots1", Root) is { } side ? Host.Child("m_itemBag", side) : null;

    /// <summary>GetSwapPriceText: the take-off fee (FUN_1406284f0 by gem level) of every gem, summed by tag. A short cost
    /// gives the missing line and false; else the confirm text (the exe keeps only the last cost line), with the meso fee
    /// line when meso stands in for missing fee items, or the free text.</summary>
    public bool GetSwapPriceText(Item item, out string text)
    {
        text = "";
        if (item?.Data == null || item.Record?.Socket is not { MaxSlot: > 0 } socket || socket.Gems.Count == 0) return false;
        var costs = new SortedDictionary<int, int>();
        foreach (var info in socket.Gems)
        {
            if (info == null || info.GemId == 0) continue;
            int count = GemStoneManagePage.FeeCount(Model.Tables.GemstoneUpgrades.Level(info.GemId), item.Data.SkinType, Owner.Region);
            if (count > 0) costs[MesoTag] = (costs.TryGetValue(MesoTag, out int c) ? c : 0) + count;
        }
        long fee = 0;
        string list = "";
        foreach (var (tag, need) in costs)
        {
            int itemId = Model.Tables.Items.TagItemId(tag);
            int have = Owner.CountByTag(tag);
            if (have < need)
            {
                if (tag != MesoTag)
                {
                    text = ClientFormat.Format(Owner.T("s_itemsocketsystem_socket_swap_price"), Model.Tables.ItemName(itemId), need - have);
                    return false;
                }
                fee += (long)(need - have) * FeePerUnit;
                if (Owner.Meso() < fee)
                {
                    text = ClientFormat.Format(Owner.T("s_itemsocketsystem_socket_swap_price"), Model.Tables.ItemName(itemId), need - have);
                    return false;
                }
            }
            if (list.Length > 0) list += ", ";
            list = ClientFormat.Format(Owner.T("s_itemsocketsystem_socket_swap_price"), Model.Tables.ItemName(itemId), need);   // the exe overwrites
        }
        if (costs.Count > 0)
        {
            text = ClientFormat.Format(Owner.T("s_itemsocketsystem_socket_swap_confirm"), list);
            if (fee != 0) text += "\n" + ClientFormat.Format(Owner.T("s_itemenchant_fee"), AchieveTexts.Group(fee));
        }
        else text = Owner.T("s_itemsocketsystem_socket_swap_confirm_free");
        return true;
    }

    /// <summary>GemStoneSlot (gemstoneslot.cpp) for the gem slots; every other name the base.</summary>
    public override object GetBinding(string name)
    {
        if (Model == null || name == null || !gemSlots.ContainsKey(name)) return base.GetBinding(name);
        var slot = new List<(string, object)>();
        return SlotMembers(name, slot) ? Host.Obj(slot.ToArray()) : null;
    }

    public override bool SlotMembers(string name, List<(string, object)> slot)
    {
        if (Model == null || name == null || !gemSlots.TryGetValue(name, out var record)) return base.SlotMembers(name, slot);
        if (record.Gem == null) slot.Add(("lock", record.Locked));
        else if (!ItemSlot.Build(slot, record.Gem, Model.HasLocalPlayer, 0x415, Model, Model.ItemSlotSources)) return false;
        slot.Add(("text", GemSlotText(record)));
        return true;
    }
}
