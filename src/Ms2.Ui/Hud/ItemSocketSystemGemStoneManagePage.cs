using System.Globalization;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// ItemSocketSystemPageGemStoneManage (client/ms2/uiitemsocketsystemdialog.cpp, tab 1, the gem put on / off page): the socketed
/// equipment, the gems that fit the selected one, the selected item and its socket slots. onIndexChangeSlot0 selects an item,
/// onIndexChangeSlot1 asks to put a gem into the first empty slot (ItemSocketSystem mode 8, the server answers op 9) and
/// onClickSocketDel asks to take a slot's gem off (mode 10, op 11). The socket slots change only on the server's answer.
/// </summary>
public sealed class GemStoneManagePage : ItemSocketSystemPage
{
    public const string EquipmentName = "GemStoneManagePage_slots0", GemsName = "GemStoneManagePage_slots1",
        SelectedName = "GemStoneManagePage_selectedSlot", SocketName = "GemStoneManagePage_socketGemStone";
    public const string SelectEquipmentCall = Slot0Call, SelectGemCall = Slot1Call;
    /// <summary>s_strManageSound.</summary>
    public const string ManageSound = "System_Gemstone_button_01";

    /// <summary>CGemStoneItem: a socket slot's record, the gem in it (null: empty) and whether the slot is still locked.</summary>
    public sealed class SocketRecord
    {
        public Item Gem;
        public bool Locked;
    }

    readonly List<Item> equipment = new();
    readonly List<Item> gems = new();
    /// <summary>m_gemsByUid: every gemstone in the gem category (a CAtlMap; kept in the bag's order here).</summary>
    readonly List<Item> gemsByUid = new();
    readonly List<SocketRecord> sockets = new();
    readonly List<Item> socketItems = new();
    Item selected;
    object equipmentControl, gemControl;
    int selectedType;

    /// <summary>m_state: 0 nothing selected, 1 an item selected.</summary>
    public int State { get; private set; }
    public Item Selected => selected;
    public IReadOnlyList<Item> Equipment => equipment;
    public IReadOnlyList<Item> Gems => gems;
    public IReadOnlyList<SocketRecord> Sockets => sockets;

    GemstoneUpgradeTable Table => Model.Tables.GemstoneUpgrades;

    /// <summary>vfunc_7: m_gemStoneManagePage, the equipment (FUN_140f70770) and the gems (FUN_140f70ad0), the two bags, the
    /// debug button hidden (no debug mode here), the equipment bag (0x415, 0x20, slot callback FUN_140f72e60), the gem bag
    /// (0x15, 0x20) and the selected slot (0x405, 0x20), initData {bagId0, bagId1, selectedSlotId}, state 0, the item events,
    /// both selections cleared.</summary>
    protected override void Init(object dialogRoot)
    {
        base.Init(dialogRoot);
        if (Root == null) return;
        BuildEquipment();
        BuildGems();
        CreateItemSlotBag(EquipmentName, equipment, 0x415, 0x20);
        CreateItemSlotBag(GemsName, gems, 0x15, 0x20);
        CreateItemInfoSlot(SelectedName, selected, 0x405, 0x20);
        State = 0;
        Present();
    }

    protected override string RootName => "m_gemStoneManagePage";

    protected override void Present()
    {
        if (Drawn != null) return;
        equipmentControl = Host.Child("m_slots0", Root) is { } s0 ? Host.Child("m_itemBag", s0) : null;
        gemControl = Host.Child("m_slots1", Root) is { } s1 ? Host.Child("m_itemBag", s1) : null;
        if (Host.Child("m_debugBtnFillIngredient", Root) is { } b) Host.SetVisible(b, false);
        ToMovie(SocketBoard.Empty);
        if (Board.Moment != SocketMoment.Start) ToMovie(Board);
    }

    protected override void ToMovie(SocketBoard b)
    {
        if (b.Moment == SocketMoment.Start)
        {
            Invoke("initData", Host.Obj(("bagId0", EquipmentName), ("bagId1", GemsName), ("selectedSlotId", SelectedName)));
            ClearListSelection(equipmentControl);
            ClearListSelection(gemControl);
            return;
        }
        var data = new List<(string, object)> { ("itemName", b.Name), ("openCount", (uint)OpenCount), ("socketBagId", SocketName) };
        if (b.Hint.Length > 0) data.Add(("desc", b.Hint));
        Invoke("playSelect", Host.Obj(data.ToArray()));
    }

    const string AllLockedKey = "$s_itemsocketsystem_gemstonemanage_msg_socket_lock_all";
    int OpenCount => selected?.Record?.Socket?.Gems.Count ?? 0;

    // ---- the drawn window --------------------------------------------------------------------------------------------------

    internal override int ListCount => 2;
    internal override SocketList List(int list) => list == 0
        ? new(EquipmentName, equipment.Count, State == 1 ? IndexOf(equipment, selected.Uid) : -1, -1, 1, Array.Empty<int>())
        : new(GemsName, gems.Count, IndexOf(gems, pickedGem), -1, 1, Array.Empty<int>());

    internal override void ChooseItem(int list, long uid)
    {
        if (list == 0) { if (IndexOf(equipment, uid) is >= 0 and var i) SelectEquipment(equipment[i]); }
        else if (IndexOf(gems, uid) is >= 0 and var g) AskPutOn(gems[g]);
    }

    internal override void TakeOut(int socket) => AskPutOff(socket);

    /// <summary>The gem the question on the screen is about, marked in its list until the answer.</summary>
    long pickedGem;

    void ClearGemChoice()
    {
        pickedGem = 0;
        ClearListSelection(gemControl);
        Shown?.ListsChanged();
    }

    /// <summary>The selected item is gone: nothing selected, the lists as they are.</summary>
    protected override void DropGone()
    {
        if (State == 0 || selected != null && Owner.FindItem(selected.Uid) != null) return;
        selected = null;
        State = 0;
        pickedGem = 0;
        SetInfoSlotItem(SelectedName, null);
        DestroyItemSlotBag(SocketName);
        sockets.Clear(); socketItems.Clear();
        SetBoard(SocketBoard.Empty);
    }

    /// <summary>The sockets with their texts: the gem's first option, or that the socket is locked or empty.</summary>
    IReadOnlyList<SocketHole> Holes() => sockets.Select((r, i) => new SocketHole(Idx(SocketName, i), r.Locked, r.Gem != null
        ? new ItemTooltip(Model, 0x20).GemOptionText(r.Gem.Data)
        : r.Locked ? "$s_itemsocketsystem_gemstonemanage_msg_socket_lock" : "$s_itemsocketsystem_gemstonemanage_msg_socket_empty")).ToArray();

    /// <summary>vfunc_1 and vfunc_2: the base, then ResetState.</summary>
    public override void Hide() { base.Hide(); if (!Owner.PaysOn(this)) Reset(); }
    public override void Close() { base.Close(); Reset(); }

    /// <summary>ResetState: the bags, the info slot and the socket bag dropped, nothing selected, the lists cleared.</summary>
    void Reset()
    {
        DestroyItemSlotBag(EquipmentName);
        DestroyItemSlotBag(GemsName);
        DestroyItemInfoSlot(SelectedName);
        DestroyItemSlotBag(SocketName);
        selected = null;
        equipment.Clear(); gems.Clear(); gemsByUid.Clear(); sockets.Clear(); socketItems.Clear();
        equipmentControl = gemControl = null;
        State = 0;
        selectedType = 0;
        pickedGem = 0;
    }

    /// <summary>FUN_140f70770: the inventory's categories 0 and 1 items with a usable socket that has slots, then the worn
    /// layers 0 and 1 items with a socket that has slots.</summary>
    void BuildEquipment()
    {
        equipment.Clear();
        foreach (int cat in new[] { 0, 1 })
            foreach (var it in Owner.InventoryItems(cat))
                if (it?.Record?.Socket is { MaxSlot: > 0 } && ItemSocketScroll.CanUseSocket(it, Owner.Feature)) equipment.Add(it);
        foreach (int layer in new[] { 0, 1 })
            foreach (var w in Owner.WornItems(layer))
                if (w?.Record?.Socket is { MaxSlot: > 0 }) equipment.Add(w);
    }

    /// <summary>FUN_140f70ad0: m_gemsByUid, the gem category's gemstones.</summary>
    void BuildGems()
    {
        gemsByUid.Clear();
        foreach (var it in Owner.InventoryItems(GemCategory))
            if (it?.Data is { IsGemstone: true }) gemsByUid.Add(it);
    }

    /// <summary>FUN_140222ce0: the gem mask an item's gems need: 8 a skin, 1 a hand or two-handed item (FUN_14053d2f0), 2 the
    /// armour subtypes (FUN_14053d600), 4 the accessory subtypes (FUN_14053d5c0), else 0xf; 0 without data.</summary>
    public static int GemMaskOf(ItemData d, Func<ItemData, bool> isHandOrTwoHanded)
    {
        if (d == null) return 0;
        if (d.HasSkinType) return 8;
        if (isHandOrTwoHanded(d)) return 1;
        if (d.EquipSubtype is 0xd or 0xe or 0xf or 0x10 or 0x11 or 0x16) return 2;
        if (d.EquipSubtype is 0xc or 0x12 or 0x13 or 0x14 or 0x15) return 4;
        return 0xf;
    }

    int GemMask(ItemData d)
    {
        var slots = new BeautyItemSlots(Model.Tables.Items.Get, Model.Tables.ItemModels.Get);
        return GemMaskOf(d, slots.IsHandOrTwoHanded);
    }

    /// <summary>FUN_140f70c70: the gems whose table row fits the selected item's mask (once per mask).</summary>
    void FilterGems()
    {
        if (selected?.Data == null) return;
        int type = GemMask(selected.Data);
        if (type == selectedType) return;
        gems.Clear();
        foreach (var it in gemsByUid)
        {
            if (FitsMask(it, type)) gems.Add(it);
        }
        RefreshBag(GemsName);
        if (gemControl != null) Host.Invoke(gemControl, "update");
        selectedType = type;
    }

    bool FitsMask(Item gem, int type) => gem?.Data != null && Table.Find(gem.ItemId) is { } row && (row.Mask & (uint)type) != 0;

    public override bool OnCallback(string name, object[] args)
    {
        if (Is(name, SelectEquipmentCall))
        {
            int i = IntArg(args, 0);
            if (i >= 0 && i < equipment.Count) SelectEquipment(equipment[i]);
            return true;
        }
        if (Is(name, SelectGemCall))
        {
            int i = IntArg(args, 0);
            if (i >= 0 && i < gems.Count) AskPutOn(gems[i]);
            return true;
        }
        if (Is(name, SocketDelCall))
        {
            AskPutOff((int)(uint)IntArg(args, 0));
            return true;
        }
        return false;
    }

    /// <summary>vfunc_5: the input on, then op 9 (a gem put on), 11 (a gem taken off) and 18 (the error).</summary>
    public override void OnPacket(ItemSocketSystemPacket p)
    {
        if (Root == null) return;
        SetInput(true);
        switch (p.Op)
        {
            case ItemSocketSystemOp.EquipGemResult: OnSocketChanged(p, true); break;
            case ItemSocketSystemOp.UnequipGemResult: OnSocketChanged(p, false); break;
            case ItemSocketSystemOp.Error: ClearGemChoice(); OnError(p); break;
        }
    }

    /// <summary>SelectEquipment (@0x140f70f90): the item found again, the sound, the selected slot, the socket bag
    /// (FUN_140f71ea0), playSelect {itemName, openCount, socketBagId, desc}, state 1; with open slots the gems that fit.</summary>
    public void SelectEquipment(Item item)
    {
        if (Root == null || item?.Record?.Socket == null) return;
        if (Owner.FindItem(item.Uid) == null) { Error("s_itemsocketsystem_error_invalid_target"); return; }
        Owner.Sound(ManageSound);
        selected = item;
        SetInfoSlotItem(SelectedName, selected);
        BuildSockets();
        State = 1;
        SetBoard(new SocketBoard
        {
            Moment = SocketMoment.Chosen, Uid = selected.Uid, Binding = SelectedName, Name = ColoredName(selected), Holes = Holes(),
            Hint = OpenCount == 0 ? AllLockedKey : "",
        });
        if (OpenCount > 0) FilterGems();
        ClearGemChoice();
    }

    /// <summary>FUN_140f71ea0: a record per open slot (its gem, CreateGemStoneItem not bound), then a locked record per locked
    /// slot, the socket bag (0x415, 0x20); without an open slot the "socket_lock_all" desc.</summary>
    void BuildSockets()
    {
        DestroyItemSlotBag(SocketName);
        sockets.Clear();
        socketItems.Clear();
        var socket = selected?.Record?.Socket;
        if (socket == null) return;
        int open = socket.Gems.Count;
        for (int i = 0; i < open; i++)
        {
            var info = socket.Gems[i];
            sockets.Add(new SocketRecord { Gem = info != null && info.GemId != 0 ? CreateGemStoneItem(info, 0, false) : null });
        }
        int locked = ItemSocketScroll.LockedSlotCount(socket);
        for (int i = 0; i < locked; i++) sockets.Add(new SocketRecord { Locked = true });
        foreach (var r in sockets) socketItems.Add(r.Gem);
        CreateItemSlotBag(SocketName, socketItems, 0x415, 0x20);
    }

    /// <summary>FUN_1406284f0(rate, skinType): the fee tag (always 0x60) and its count: 0 for a skin; region 3 rate² × 100 + 100
    /// up to rate 7, else rate² × 200 − 4800 rounded to the thousand (CLua::Round(x, -3)); every other region rate × 2 + 8.</summary>
    public static int FeeCount(int rate, int skinType, int region)
    {
        if (skinType > 0) return 0;
        if (region != 3) return rate * 2 + 8;
        if (rate <= 7) return rate * rate * 100 + 100;
        return (int)(Math.Round((rate * rate * 200 - 0x12c0) / 1000.0, MidpointRounding.AwayFromZero) * 1000);
    }

    int FeeCountOf(int gemId) => FeeCount(Table.Level(gemId), selected.Data.SkinType, Owner.Region);

    /// <summary>FUN_140f71330: the sound, then the put-on ask; refused → the gem selection cleared.</summary>
    void AskPutOn(Item gem)
    {
        if (Root == null || gem == null) return;
        Owner.Sound(ManageSound);
        pickedGem = gem.Uid;
        if (AskGemPutOn(selected, -1, gem)) Shown?.ListsChanged(); else ClearGemChoice();
    }

    /// <summary>FUN_14062a3d0(item, slot, gem, cb) (itemsocketsystemutil.cpp): the target slot (-1: the first empty open one),
    /// refused with socket_lock_all / socket_lock / socket_used; the fee ask "put_on" (slot+1, the fee tag's item name, count)
    /// or "put_on_free" (slot+1), a yes/no box whose yes sends mode 8 (FUN_140f72bc0 → SendItemSocketSystem) and whose no clears
    /// the gem selection.</summary>
    bool AskGemPutOn(Item item, int slot, Item gem)
    {
        if (item?.Data == null || gem == null) return false;
        var socket = item.Record?.Socket;
        if (socket == null || socket.MaxSlot == 0) return false;
        int open = socket.Gems.Count;
        if (open == 0) { Error("s_itemsocketsystem_error_socket_lock_all"); return false; }
        if (slot >= open) { Error("s_itemsocketsystem_error_socket_lock"); return false; }
        int target = -1;
        if (slot == -1)
        {
            for (int i = 0; i < open; i++)
                if ((socket.Gems[i]?.GemId ?? 0) == 0) { target = i; break; }
        }
        else
        {
            if (!IsSlotEmpty(socket, slot)) { Error("s_itemsocketsystem_error_socket_used"); return false; }
            target = slot;
        }
        if (target == -1) { Error("s_itemsocketsystem_error_socket_used"); return false; }
        int count = FeeCount(Table.Level(gem.ItemId), item.Data.SkinType, Owner.Region);
        int feeItem = Model.Tables.Items.TagItemId(MesoTag);
        string msg = count > 0
            ? ClientFormat.Format(Owner.T("s_itemsocketsystem_msg_ask_gemstone_put_on"), target + 1, Model.Tables.ItemName(feeItem), AchieveTexts.Group(count))
            : ClientFormat.Format(Owner.T("s_itemsocketsystem_msg_ask_gemstone_put_on_free"), target + 1);
        long itemUid = item.Uid, gemUid = gem.Uid;
        var box = MessageBoxQueue.CreateWithCallback(msg, 1, (button, _) => OnPutOnAnswer(button, itemUid, gemUid, target));
        box.Args.Add(gemUid.ToString(CultureInfo.InvariantCulture));
        box.Args.Add(target.ToString(CultureInfo.InvariantCulture));
        box.EnterAllowed = false;   // FUN_141a024a0(0), itemsocketsystemutil.cpp:1186
        Owner.Question(box);
        return true;
    }

    /// <summary>FUN_140f72bc0: yes → SendItemSocketSystem (@0x14062abb0: the item found again, else invalid_target; mode 8
    /// {item, gem, slot}); no → the gem selection cleared. The answer is about the item and the gem it was asked for, not about
    /// what is selected by now.</summary>
    bool OnPutOnAnswer(int button, long itemUid, long gemUid, int slot)
    {
        if (button == 0 && SendPutOn(itemUid, gemUid, slot)) return true;
        ClearGemChoice();
        return true;
    }

    bool SendPutOn(long itemUid, long gemUid, int slot)
    {
        if (Owner.IsClosed || Owner.Waits != BoardWait.None) return false;
        if (Owner.FindItem(itemUid)?.Record?.Socket is not { } socket) { Error("s_itemsocketsystem_error_invalid_target"); return false; }
        if (!Owner.InInventory(gemUid)) { Error("s_itemsocketsystem_error_invalid_target_gemstone"); return false; }
        if (!IsSlotEmpty(socket, slot)) { Error("s_itemsocketsystem_error_socket_used"); return false; }
        if (!Owner.Ask(this, new ItemSocketEquipGemRequest(itemUid, gemUid, (byte)slot), ItemSocketSystemOp.EquipGem, itemUid, gemUid, slot, pays: true)) return false;
        SetInput(false);
        return true;
    }

    static bool IsSlotEmpty(ItemSocket socket, int slot) =>
        slot < 0 || slot >= socket.Gems.Count || (socket.Gems[slot]?.GemId ?? 0) == 0;

    /// <summary>The mesos that stand in for the missing fee items, and whether the player lacks them.</summary>
    (long Fee, bool Lack) PutOffFee(int count, out int have)
    {
        have = count > 0 ? Owner.CountByTag(MesoTag) : 0;                    // GetItemCountByTag(0x60, grade)
        long fee = Math.Max(0, count - have) * (long)FeePerUnit;
        return (fee, Owner.Meso() < fee);
    }

    /// <summary>FUN_140f71530(slot): an empty slot → socket_empty; the fee (FUN_1406284f0) in the tag 0x60 item: the count
    /// box (type 0x1a, the fee item, title s_itemsocketsystem_text_item_count(_lack) have / need, yes/no) with the missing
    /// units at 1000 meso each as s_itemenchant_fee, lacking when the meso does not cover it; no fee → "put_off_free" (type 1).
    /// The answer goes to FUN_140f72c80 with the slot and the lack.</summary>
    void AskPutOff(int slot)
    {
        if (selected?.Data == null) return;
        var socket = selected.Record?.Socket;
        if (socket == null || socket.MaxSlot == 0) return;
        if (socket.Gems.Count == 0) return;
        if (IsSlotEmpty(socket, slot)) { Error("s_itemsocketsystem_error_socket_empty"); return; }
        int count = FeeCountOf(socket.Gems[slot].GemId);
        int itemId = Model.Tables.Items.TagItemId(MesoTag);
        var (fee, lack) = PutOffFee(count, out int have);
        MessageBoxData box;
        if (count > 0)
        {
            int grade = ItemTooltip.ItemRank(Model.Tables.Items, itemId);
            string msg = ClientFormat.Format(Owner.T("s_itemsocketsystem_msg_ask_gemstone_put_off"), slot + 1, AchieveTexts.Group(count));
            if (fee != 0) msg += "\n" + ClientFormat.Format(Owner.T("s_itemenchant_fee"), AchieveTexts.Group(fee));
            box = MessageBoxQueue.CreateWithCallback(msg, 0x1a, null);
            if (Item.Create(Model.Tables.Items, itemId, grade) is { } feeItem)
                box.SetItemEntry(feeItem, Model.Tables.ItemName(itemId), 0, 0, 0, 0, 0, Model.Tables.Items.TextColor);
            box.Title = ClientFormat.Format(Owner.T(lack ? "s_itemsocketsystem_text_item_count_lack" : "s_itemsocketsystem_text_item_count"),
                AchieveTexts.Group(have), AchieveTexts.Group(count));
            box.SetButtonPreset(1);
        }
        else
        {
            box = MessageBoxQueue.CreateWithCallback(ClientFormat.Format(Owner.T("s_itemsocketsystem_msg_ask_gemstone_put_off_free"), slot + 1), 1, null);
        }
        long itemUid = selected.Uid;
        int gemId = socket.Gems[slot].GemId;
        box.Callback = (button, _) => OnPutOffAnswer(button, itemUid, slot, gemId, count, fee);
        box.Args.Add(slot.ToString(CultureInfo.InvariantCulture));
        box.Args.Add(lack ? "1" : "0");
        box.EnterAllowed = false;   // FUN_141a024a0(0) for both box types, itemsocketsystempagesbase.cpp:1234
        Owner.Question(box);
    }

    /// <summary>FUN_140f72c80: yes → the item found again (else invalid_target), lacking → lack_price, else mode 10
    /// {item, slot} (FUN_140628b70, no gem uid). The socket must still hold the gem the fee was asked for. When the fee is another one by now (the fee items
    /// went or came while it asked), it asks again with that.</summary>
    bool OnPutOffAnswer(int button, long itemUid, int slot, int gemId, int count, long asked)
    {
        if (button != 0 || Owner.IsClosed || Owner.Waits != BoardWait.None) return true;
        if (Owner.FindItem(itemUid)?.Record?.Socket is not { } socket) { Error("s_itemsocketsystem_error_invalid_target"); return true; }
        if (IsSlotEmpty(socket, slot)) { Error("s_itemsocketsystem_error_socket_empty"); return true; }
        if (socket.Gems[slot].GemId != gemId) { Error("s_itemsocketsystem_error_invalid_target_gemstone"); return true; }
        var (fee, lack) = PutOffFee(count, out _);
        if (lack) { Error("s_itemsocketsystem_error_lack_price"); return true; }
        if (fee != asked) { if (selected?.Uid == itemUid) AskPutOff(slot); return true; }
        if (Owner.Ask(this, new ItemSocketUnequipGemRequest(itemUid, (byte)slot, 0), ItemSocketSystemOp.UnequipGem, itemUid, slot: slot, pays: true)) SetInput(false);
        return true;
    }

    /// <summary>FUN_140f72460 (op 9) and FUN_140f727e0 (op 11): the item found again with a socket, the gem selection
    /// cleared, the slot's record gets the server's gem (op 9) or none (op 11) and its slot is drawn again; a worn item marks
    /// the restore. The item's own socket is the inventory update's.</summary>
    void OnSocketChanged(ItemSocketSystemPacket p, bool equip)
    {
        var item = Owner.FindItem(p.Uid);
        if (item?.Record?.Socket == null) return;
        if (equip && p.Gem == null) return;
        int slot = p.Slot;
        ClearGemChoice();
        if (!Owner.InInventory(p.Uid)) SetRestoreInventory();
        // The sockets on the screen are the selected item's.
        if (selected?.Uid != p.Uid || slot < 0 || slot >= sockets.Count) return;
        var record = sockets[slot];
        record.Gem = equip ? CreateGemStoneItem(p.Gem, 0, false) : null;
        socketItems[slot] = record.Gem;
        RefreshInfoSlot(Idx(SocketName, slot));
        Board = Board with { Holes = Holes() };
        Shown?.Show(Board, false);
    }

    // ---- the item events ---------------------------------------------------------------------------------------------------

    /// <summary>vfunc_4: the gem's slot drawn again. Here the equipment's too: its sockets may have changed.</summary>
    public override void ItemUpdated(Item item)
    {
        if (Root == null || item == null) return;
        if (item.Data is { IsGemstone: true })
        {
            if (FindItemByUid(item.Uid, gemsByUid, out int all) != null) gemsByUid[all] = item;
            Renew(item, GemsName, gems);
        }
        else if (Renew(item, EquipmentName, equipment) && selected?.Uid == item.Uid)
        {
            selected = item;
            SetInfoSlotItem(SelectedName, item);
            if (!Owner.PaysOn(this)) ShowNewSockets();                       // the answer of a payment changes its socket itself
        }
    }

    /// <summary>The selected item's sockets changed outside of this window (a scroll opened one, say): they are shown as they are now.</summary>
    void ShowNewSockets()
    {
        if (State != 1 || selected.Record?.Socket is not { } socket) return;
        int open = socket.Gems.Count;
        bool same = sockets.Count == open + ItemSocketScroll.LockedSlotCount(socket);
        for (int i = 0; same && i < sockets.Count; i++)
            same = sockets[i].Locked == i >= open && (sockets[i].Gem?.ItemId ?? 0) == (i < open ? socket.Gems[i]?.GemId ?? 0 : 0);
        if (same) return;
        BuildSockets();
        SetBoard(Board with { Holes = Holes(), Hint = open == 0 ? AllLockedKey : "" }, false);
        if (open > 0) FilterGems();
    }

    /// <summary>vfunc_2: a new gem goes into the bag and m_gemsByUid; into the bag only when it fits the selected item.</summary>
    public override void ItemAdded(Item item)
    {
        if (Root == null || item == null) return;
        if (item.Data is { IsGemstone: true })
        {
            if (FindItemByUid(item.Uid, gemsByUid, out _) == null) gemsByUid.Add(item);
            if (selectedType != 0 && FitsMask(item, selectedType) && FindItemByUid(item.Uid, gems, out _) == null) AddItemToBag(item, GemsName, gems, gemControl);
        }
        else if (item.Record?.Socket is { MaxSlot: > 0 } && ItemSocketScroll.CanUseSocket(item, Owner.Feature) && FindItemByUid(item.Uid, equipment, out _) == null)
            AddItemToBag(item, EquipmentName, equipment, equipmentControl);
    }

    /// <summary>vfunc_3: a gem gone (not an update) leaves the bag and m_gemsByUid; equipment its list.</summary>
    public override void ItemRemoved(Item item, bool updating)
    {
        if (Root == null || item == null || updating) return;
        if (item.Data is { IsGemstone: true })
        {
            if (FindItemByUid(item.Uid, gemsByUid, out int j) != null) gemsByUid.RemoveAt(j);
            Drop(item, GemsName, gems, gemControl);
        }
        else if (Owner.FindItem(item.Uid) == null) Drop(item, EquipmentName, equipment, equipmentControl);
    }

    // ---- the slots -------------------------------------------------------------------------------------------------------

    /// <summary>FUN_140f72e60, the equipment bag's slot callback: a worn item is itemEquip; a socket without an open slot is
    /// itemSeal.</summary>
    protected override void SlotExtras(string name, Item item, List<(string, object)> slot)
    {
        if (item == null || !name.StartsWith(EquipmentName + ".", StringComparison.Ordinal)) return;
        var socket = item.Record?.Socket;
        bool seal = socket != null && socket.Gems.Count == 0;
        if (!Owner.InInventory(item.Uid)) slot.Add(("itemEquip", 1));
        slot.Add(("itemSeal", seal));
    }

    /// <summary>GemStoneSlot (client/ms2/gemstoneslot.cpp): a gem's item slot, else {lock}; then "text", the gem's first option
    /// text, else the lock or empty line.</summary>
    public override object GetBinding(string name)
    {
        if (Model == null || name == null || !name.StartsWith(SocketName + ".", StringComparison.Ordinal)) return base.GetBinding(name);
        if (!int.TryParse(name.AsSpan(SocketName.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int i)
            || i < 0 || i >= sockets.Count) return null;
        var record = sockets[i];
        var slot = new List<(string, object)>();
        if (record.Gem != null)
        {
            if (!ItemSlot.Build(slot, record.Gem, Model.HasLocalPlayer, 0x415, Model, Model.ItemSlotSources)) return null;
            var tip = new ItemTooltip(Model, 0x20);
            slot.Add(("text", tip.GemOptionText(record.Gem.Data)));
        }
        else
        {
            slot.Add(("lock", record.Locked));
            slot.Add(("text", record.Locked ? "$s_itemsocketsystem_gemstonemanage_msg_socket_lock" : "$s_itemsocketsystem_gemstonemanage_msg_socket_empty"));
        }
        return Host.Obj(slot.ToArray());
    }
}
