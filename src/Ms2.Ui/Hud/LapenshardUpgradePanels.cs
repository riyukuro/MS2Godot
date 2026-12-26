using System.Globalization;
using Ms2.Avm2;
using Ms2.Quest;
using Ms2.Ui.Items;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// The upgrade tab's three panels (uilapenshardsystemdialog.cpp), fed by the tab's vfunc_2 through <see cref="PanelEvent"/>:
/// LapenshardSourceItemSlotBagPanel (the lapenshards that can be upgraded, bag "LapenshardSourceItemSlotBag"),
/// LapenshardIngredientItemSlotBagPanel (the fodder of the source's group, bag "LapenshardIngredientItemSlotBag") and
/// LapenshardUpgradeSlotPanel (the body frames, the source, result and ingredient slots, the success rate and the result).
/// <para>The source and ingredient bags are LapenshardSlotBags of kind 0 (BindBag(.., 0), uilapenshardsystemdialog.cpp:1168, :1284;
/// FUN_140a702f0, lapenshardslotbag.cpp:63), so their slots carry 0x400 (LapenshardSlot::vfunc_8, lapenshardslot.cpp:352): the movie's
/// disableDrag. No drag starts from them, so LapenshardSlot's drag sounds and SelectSlot (vfunc_20/21, :212, :232) never run here.
/// The tab's movie (LapenshardUpgradeTab.configUI) listens to INDEX_CHANGE and ITEM_CLICK only, never RIGHT_CLICK, so no
/// notifySlotUse (vfunc_14) comes either; SelectSourceItem (@0x140c63bb0) and SelectIngredientItem (@0x140c64390) play no sound.
/// The fee is FUN_1418fec00(1, meso, false) (:2391): the feature variant FUN_14036d6d0 only applies to currency 3 with bAlt
/// (uicommon.cpp FUN_1418fec00), never to meso.</para>
/// <para>Not ported, because nothing differs: the client resets (FUN_1422dd1d0, the data provider's cleanUp) and validates (vfunc_24(true))
/// the source and ingredient tile lists around the bagId (@0x140c5d530, @0x140c63a00, @0x140c63d40). In the movie the bagId setter
/// rebuilds the data provider itself, so a rebuilt bag keeps no row of the last one and the list is validated when it is shown
/// (ARebuiltTileListKeepsNoRowOfTheLastBag runs the rebuild with a shorter bag). The tab bar's vfunc_24(true) (:741) is the
/// dialog's, not this page's.</para>
/// </summary>
public sealed partial class LapenshardUpgradeTabPage
{
    public const string SourceBag = "LapenshardSourceItemSlotBag", IngredientBag = "LapenshardIngredientItemSlotBag",
        SlotBag = "lapenshardUpgradeIngredientSlotBag";
    public const string SourceSlot = "lapenshardUpgradeSourceSlot", ResultSlot = "lapenshardUpgradeResultSlot",
        SuccessSlot = "lapenshardUpgradeSuccessSlotID", FailSlot = "lapenshardUpgradeFailSlotID";
    /// <summary>LapenshardSlot::vfunc_8 (lapenshardslot.cpp:348) for a bag item of kind 0: 0x49 | 0x24 | 0x400, less the 0x20 that
    /// only acts on equipment (FUN_14053cbc0 never passes for a lapenshard).</summary>
    public const int BagSlotFlags = 0x44d;
    /// <summary>The info slots' icon type and flags (UpdateSourceAndResultSlots) and the slot bag's (FUN_140c65540).</summary>
    public const int InfoSlotStyle = 0x40401, InfoSlotFlags = 0x2020, SlotBagStyle = 0x20403;

    readonly List<Item> sourceItems = new(), ingredientItems = new(), slotItems = new();
    readonly List<int> slotKinds = new();
    readonly Dictionary<string, ItemInfoSlot> infoSlots = new();
    readonly HashSet<string> pushed = new();
    /// <summary>The slot panel's own m_spSource (copied from the tab by its vfunc_3).</summary>
    Item panelSource;
    object body;
    string ingredientBagName = "";

    public IReadOnlyList<Item> SourceItems => sourceItems;
    public IReadOnlyList<Item> IngredientItems => ingredientItems;
    public IReadOnlyList<Item> SlotItems => slotItems;

    public LapenshardUpgradeTabPage() { PanelEvent += OnPanelEvent; }

    void OnPanelEvent(int ev)
    {
        // source panel vfunc_5; while a fusion is paid for the lists keep what went into it, the client's change under it
        if (ev is 2 or 8 or 0xc && State != 3 && !Pays) BuildSourceBag();
        // ingredient panel vfunc_5
        if (ev is 2 or 3 or 8 or 9 or 0xc) { if (State != 3 && !Pays) BuildIngredientBag(); }
        else if (ev is 6 or 7) ClearIngredientBag();
        // upgrade slot panel vfunc_5
        SlotPanelEvent(ev);
    }

    static string Idx(string bag, int i) => $"{bag}.{i}";

    static bool ParseIdx(string name, string bag, out int index)
    {
        index = -1;
        var prefix = bag + ".";
        return name != null && name.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out index);
    }

    /// <summary>FUN_140528e20 (item.cpp): locked (LockState 1), or a timed lock (0) not yet expired.</summary>
    bool IsBound(Item i) => i.LockState == 1 || (i.LockState == 0 && Now() < i.UnlockTime);

    long Now() => new DateTimeOffset(Owner.Model.Now).ToUnixTimeSeconds();

    /// <summary>FUN_140c60920 (@0x140c60920): the lapenshards of category 0xd (inventory first, then the worn ones when
    /// <paramref name="withEquipped"/>), filtered in the client's order; an equipped item is added as is, any other a copy.</summary>
    List<Item> Collect(bool checkUse, bool withBound, bool withEquipped, bool tableOnly, int kind, long excludeUid)
    {
        var res = new List<Item>();
        var m = Owner?.Model;
        if (m == null || !m.HasLocalPlayer) return res;
        var table = m.Tables.Lapenshards;
        var all = new List<Item>(Owner.InventoryItems(0xd));
        if (withEquipped)
        {
            var seen = new HashSet<int>();
            for (int s = 1; s <= LapenshardEquipTabPage.Slots; s++)
            {
                int id = Owner.WornItemId(s);
                if (id == 0 || !seen.Add(id)) continue;
                if (tableOnly && !table.HasUpgrade(id)) continue;
                var w = Item.Create(m.Tables.Items, id, ItemTooltip.ItemRank(m.Tables.Items, id));
                if (w == null) continue;
                w.IsEquipped = true;                  // InitWithCount(id, grade, 0, 1) through the worn list
                // STILL-OPEN: the client lists the worn map (FUN_14152f960, mypc.cpp:4276) in hash order; here slot order
                if (w.Data.TransferType == 2) w.MadeBinding = Owner.Me();   // FUN_140c60920: BindToCharacter(MyPC FUN_141656a80, vfunc_77)
                all.Add(w);
            }
        }
        foreach (var it in all)
        {
            if (it?.Data == null) continue;
            if (checkUse)
            {
                if (!Owner.CanUseItem(it) || !it.Data.IsJobAllowed(m.Player.JobGroup) || !it.Data.IsLevelAllowed(m.Player.Level)) continue;
            }
            if (!it.Data.IsLapenshard) continue;
            if (!withBound && IsBound(it)) continue;
            if (tableOnly && !table.HasUpgrade(it.ItemId)) continue;
            if (kind != 0 && table.Group(it.ItemId) != kind) continue;
            if (excludeUid != 0 && it.Uid == excludeUid) continue;
            res.Add(it.IsEquipped ? it : it.Clone());
        }
        return res;
    }

    void PushBag(string bag, int count)
    {
        if (Drawn is { } drawn) { drawn.ListsChanged(); return; }
        for (int i = 0; i < count; i++) { var n = Idx(bag, i); pushed.Add(n); host.Push(n); }
    }

    void DropBag(string bag)
    {
        var drop = pushed.Where(n => n.StartsWith(bag + ".", StringComparison.Ordinal)).ToList();
        foreach (var n in drop) { pushed.Remove(n); Owner?.Model?.UnregisterBinding(n); }   // DragSlotBag::ClearSlots, dragslotbag.cpp:42
    }

    // ---- LapenshardSourceItemSlotBagPanel ---------------------------------------------------------------------

    /// <summary>vfunc_3: the bag's list (FUN_140c60920 with no use check, bound and worn ones, table rows only), the tile list's
    /// bagId and its slots.</summary>
    void BuildSourceBag()
    {
        if (host == null || root == null || Owner?.Model == null || !Owner.Model.HasLocalPlayer) return;
        var bag = ListPart("m_sourceItemBag");
        if (bag == null && Drawn == null) return;
        DropBag(SourceBag);
        sourceItems.Clear();
        sourceItems.AddRange(Collect(false, true, true, true, 0, 0));
        if (bag != null) host.Set(bag, "bagId", SourceBag);
        PushBag(SourceBag, sourceItems.Count);
    }

    /// <summary>A tile list of the movie, emptied; null for a drawn window.</summary>
    object ListPart(string name)
    {
        if (Drawn != null || host.Get(root, name) is not { } bag) return null;
        host.Invoke(bag, "resetRenderer");
        host.Set(bag, "selectedIndex", -1);
        return bag;
    }

    /// <summary>SelectSourceItem (@0x140c63bb0).</summary>
    void SelectSourceItem(int index)
    {
        if (index < 0 || index >= sourceItems.Count) return;
        SendMode3(sourceItems[index]);
    }

    // ---- LapenshardIngredientItemSlotBagPanel -----------------------------------------------------------------

    /// <summary>vfunc_4 (@0x140c64160): the bag and its list go, the chosen ingredients clear, then event 0xd.</summary>
    void ClearIngredientBag()
    {
        if (ingredientBagName.Length > 0) { DropBag(ingredientBagName); ingredientBagName = ""; }
        ingredientItems.Clear();
        ClearIngredients();
        Notify(0xd);
    }

    /// <summary>vfunc_3 (@0x140c63d40).</summary>
    void BuildIngredientBag()
    {
        if (host == null || root == null) return;
        ClearIngredientBag();
        if (Source == null) return;
        var row = Owner.Model.Tables.Lapenshards.Get(Source.ItemId);
        if (row == null || row.MinCount <= 0) return;
        ingredientBagName = IngredientBag;
        var bag = ListPart("m_ingredientItemBag");
        if (bag == null && Drawn == null) return;
        ingredientItems.AddRange(Collect(false, false, false, false, row.Group, Source.Uid));
        var copy = Source.Clone();
        if (!IsBound(copy))
        {
            uint left = unchecked(copy.Count - 1);
            if (left > 0)
            {
                copy.SetCountClamped(unchecked((int)left));
                ingredientItems.Add(copy);
            }
        }
        if (bag != null) host.Set(bag, "bagId", ingredientBagName);
        PushBag(IngredientBag, ingredientItems.Count);
    }

    /// <summary>SelectIngredientItem (@0x140c64390).</summary>
    void SelectIngredientItem(int index)
    {
        if (index < 0 || index >= ingredientItems.Count || Source == null) return;
        var table = Owner.Model.Tables.Lapenshards;
        var srcRow = table.Get(Source.ItemId);
        if (srcRow == null) return;
        var item = ingredientItems[index];
        var itemRow = table.Get(item.ItemId);
        if (itemRow == null) return;
        if (item.HasFlags(2))
        {
            ToggleIngredient(index, GetIngredientCount(item.Uid));
            return;
        }
        int need = Math.Max(0, srcRow.MinCount - IngredientTotal);
        if (need == 0) return;
        if (itemRow.Level < 2)
        {
            ToggleIngredient(index, -(int)Math.Min(item.Count, (uint)need));
            return;
        }
        var (source, uid) = (LapenshardSystemController.KeyOf(Source), item.Uid);
        Owner.Question(MessageBoxQueue.CreateWithCallback(Owner.Model.Tables.Common("s_lapenshard_upgraded_item"), 1,
            (button, _) => { if (button == 0) UpgradedItemConfirmed(uid, source); return true; }));
    }

    /// <summary>The message box's callback (FUN_140c64bc0, result 0): the count of the item, up to the need. The client counts the need and
    /// the item's place in the list from before the question; the bag can have changed under it, so ours looks both up again.</summary>
    void UpgradedItemConfirmed(long uid, long source)
    {
        int index = ingredientItems.FindIndex(i => i.Uid == uid);
        if (root == null || State != StateSelect || index < 0 || LapenshardSystemController.KeyOf(Source) != source || ingredientItems[index].HasFlags(2)) return;
        if (Owner.Model.Tables.Lapenshards.Get(Source.ItemId) is not { } row) return;
        int need = Math.Max(0, row.MinCount - IngredientTotal);
        if (need > 0) ToggleIngredient(index, -(int)Math.Min(ingredientItems[index].Count, (uint)need));
    }

    /// <summary>FUN_140c64960 (@0x140c64960): the tab's count moves by -n, the item's by +n, the selected mark toggles, the
    /// slot refreshes and the movie's toggleIngredientSelectItem runs.</summary>
    void ToggleIngredient(int index, int n)
    {
        var item = ingredientItems[index];
        ChangeIngredientCount(item.Uid, -n);
        MarkIngredient(index, n);
    }

    void MarkIngredient(int index, int n)
    {
        var item = ingredientItems[index];
        item.SetCountClamped((int)item.Count + n);
        item.Flags ^= 2;
        if (Drawn is { } drawn) { drawn.ListsChanged(); return; }
        host.Push(Idx(IngredientBag, index));
        host.Invoke(root, "toggleIngredientSelectItem", index);
    }

    // ---- LapenshardUpgradeSlotPanel ---------------------------------------------------------------------------

    /// <summary>The slot panel's events (vfunc_5).</summary>
    void SlotPanelEvent(int ev)
    {
        if (host == null || root == null) return;
        switch (ev)
        {
            case 3 or 8: BuildSlotPanel(); break;
            case 2: if (State is 0 or 1) BuildSlotPanel(); break;
            case 5 when Drawn != null: SetBoard(false); break;
            case 5:
                host.Invoke(root, "setSuccessProb", ClientFormat.Format(Owner.Model.Tables.Common("s_lapenshard_tabname_upgrade_success_prob"), SuccessRate / 100f));
                break;
            case 4 or 0xd: UpdateIngredientCount(); break;
            case 6: ShowUpgradeResult(true); break;
            case 7: ShowUpgradeResult(false); break;
            case 9: UpdateIngredientData(); break;
        }
    }

    /// <summary>vfunc_3: the body, the source from the tab, then its frame.</summary>
    void BuildSlotPanel()
    {
        if (host == null || Owner?.Model == null || !Owner.Model.HasLocalPlayer) return;
        body = Drawn != null ? null : host.Get(root, "m_body");
        if (body == null && Drawn == null) return;
        if (body != null) ShowFillIngredientDebug();
        bool other = LapenshardSystemController.KeyOf(panelSource) != LapenshardSystemController.KeyOf(Source);
        panelSource = Source;
        if (Drawn != null)
        {
            if (State == StateSelect && panelSource != null) ReadOffer();
            SetBoard(other || State is not (StateResult or StateDone) && Board.Moment is (LapenMoment.Success or LapenMoment.Fail));
            return;
        }
        if (State == 0) host.Invoke(body, "gotoAndPlay", "start");
        else if (State == 1 && panelSource != null)
        {
            UpdateSaleRate();
            SelectFrame();
        }
    }

    /// <summary>FUN_140c67ce0 (uilapenshardsystemdialog.cpp:2005), from vfunc_3 (:1528): in debug key mode the body's m_fillIngredientDebug
    /// button is shown (vfunc_3(1), SetVisible); the movie's configUI hides it.</summary>
    void ShowFillIngredientDebug()
    {
        if (!DebugMode()) return;
        if (host.Get(body, "m_fillIngredientDebug") is { } button) host.SetVisible(button, true);
    }

    /// <summary>FUN_140c671d0: the "select" frame, the source and result slots and the ingredient list.</summary>
    // m_body->vfunc_13(label) is ASGameEntity::vfunc_13, gotoAndPlay (the label frames fade their content in)
    void SelectFrame()
    {
        host.Invoke(body, "gotoAndPlay", "select");
        UpdateSourceAndResultSlots();
        var row = offer = Owner.Model.Tables.Lapenshards.Get(panelSource.ItemId);
        if (row == null || row.Next == 0) return;
        BuildIngredientList(row);
        var data = host.Obj(("ingredient", IngredientRows()));
        if (row.Meso > 0) host.Set(data, "requireMeso", MoneyText(row.Meso));
        host.Invoke(root, "selectItem", data);
    }

    /// <summary>What the lapenshard put in takes and becomes, read for a drawn window.</summary>
    void ReadOffer()
    {
        UpdateSaleRate();
        UpdateSourceAndResultSlots();
        slotItems.Clear();
        slotKinds.Clear();
        offer = Owner.Model.Tables.Lapenshards.Get(panelSource.ItemId);
        if (offer is { Next: not 0 }) BuildIngredientList(offer);
    }

    /// <summary>The coloured name of a grade: FUN_14183e9c0.</summary>
    string RankColored(int itemId, int rank) =>
        $"<FONT color='#{Owner.Model.Tables.Items.TextColor(rank).ToString("x", CultureInfo.InvariantCulture)}'>{Owner.Model.Tables.ItemName(itemId)}</FONT>";

    int Rank(int id) => ItemTooltip.ItemRank(Owner.Model.Tables.Items, id);

    void SetInfoSlot(string name, Item item)
    {
        infoSlots[name] = new ItemInfoSlot(name, item, 0, InfoSlotStyle, InfoSlotFlags);
        pushed.Add(name);
    }

    /// <summary>UpdateSourceAndResultSlots: m_sourceSlot and m_resultSlot, and the two names.</summary>
    void UpdateSourceAndResultSlots()
    {
        var m = Owner.Model;
        var table = m.Tables.Lapenshards;
        Item src = null, res = null;
        if (panelSource != null)
        {
            src = Item.Create(m.Tables.Items, panelSource.ItemId, Rank(panelSource.ItemId));
            if (src != null) { src.Count = 0; src.Uid = panelSource.Uid; src.IsEquipped = src.Uid == 0; }
            if (table.Get(panelSource.ItemId) is { Next: not 0 } row) res = Item.Create(m.Tables.Items, row.Next, Rank(row.Next));
        }
        if (res != null) res.Count = 0;
        SetInfoSlot(SourceSlot, src);
        SetInfoSlot(ResultSlot, res);
        if (Drawn != null) return;
        foreach (var (child, name) in new[] { ("m_sourceSlot", SourceSlot), ("m_resultSlot", ResultSlot) })
            if (host.Get(body, child) is { } c) host.Invoke(c, "setData", host.Obj(("bindID", name)));
        host.Push(SourceSlot);
        host.Push(ResultSlot);
        SetName("m_sourceItemName", src);
        SetName("m_resultItemName", res);
    }

    void SetName(string child, Item item)
    {
        if (host.Get(body, child) is not { } c || host.Get(c, "textField") is not { } tf) return;
        host.SetTextAutoSizeShrink(tf);                     // SetChildTextAutoSize(name clip, "textField", 2) (:2430, :2461)
        host.Set(tf, "htmlText", item == null ? "" : RankColored(item.ItemId, item.Rarity));
    }

    /// <summary>FUN_140c65540 (@0x140c65540): the item list (the group's first item for the minimum count, then the sale-rate
    /// scaled ingredients) and its bag; the rows out.ingredient and requireMeso are the caller's.</summary>
    void BuildIngredientList(LapenshardTable.Row row)
    {
        var m = Owner.Model;
        slotItems.Clear();
        slotKinds.Clear();
        if (row.MinCount > 0)
        {
            int id = m.Tables.Lapenshards.FirstItem(row.Group);
            var it = Item.Create(m.Tables.Items, id, Rank(id));
            if (it != null) { it.Count = (uint)row.MinCount; slotItems.Add(it); slotKinds.Add(0); }
        }
        foreach (var ing in LapenshardTable.Scaled(row, SaleRateRead))
        {
            if (ing == null || ing.ItemId == 0) continue;
            var it = Item.Create(m.Tables.Items, ing.ItemId, Rank(ing.ItemId));
            if (it == null) continue;
            it.Count = (uint)ing.Count;
            if (SaleRateRead != 0 && ing.Tag is 0x5d or 0x5e or 0x5f) it.IsEvent = true;
            slotItems.Add(it);
            slotKinds.Add(ing.Tag);
        }
        DropBag(SlotBag);
        for (int i = 0; i < slotItems.Count; i++) pushed.Add(Idx(SlotBag, i));
    }

    List<object> IngredientRows()
    {
        var rows = new List<object>();
        for (int i = 0; i < slotItems.Count; i++)
        {
            var it = slotItems[i];
            rows.Add(host.Obj(("binding", Idx(SlotBag, i)), ("countText", LineCount(i, 0))));
        }
        return rows;
    }

    /// <summary>How much there is of a line and how much it takes; <paramref name="given"/>: the lapenshards given so far.</summary>
    string LineCount(int i, int given) =>
        GetIngredientCountText(slotItems[i].Data.IsLapenshard ? given : HaveOf(slotItems[i], slotKinds[i]), (int)slotItems[i].Count);

    /// <summary>FUN_140c69670: the tag's count, else the item's at its grade.</summary>
    int HaveOf(Item it, int tag) => tag != 0 ? CountByTag(tag) : CountItems(it.ItemId, it.Rarity);

    /// <summary>GetIngredientCountText: s_common_cur_max_ingredient(_lack).</summary>
    string GetIngredientCountText(int have, int need) =>
        ClientFormat.Format(Owner.Model.Tables.Common(have < need ? "s_common_cur_max_ingredient_lack" : "s_common_cur_max_ingredient"), have, need);

    string MoneyText(long meso)
    {
        var (icon, vspace) = ShopController.CurrencyIcon(1, 0);
        return icon.Length > 0 ? ClientFormat.Format(Owner.Model.Tables.Common("s_common_payment"), meso.ToString("N0", CultureInfo.InvariantCulture), icon, vspace) : "";
    }

    /// <summary>UpdateIngredientCount: the lapenshard line of the list, in the select state.</summary>
    void UpdateIngredientCount()
    {
        if (panelSource == null || State is not (0 or 1) || slotItems.Count == 0) return;
        var row = Owner.Model.Tables.Lapenshards.Get(panelSource.ItemId);
        if (row == null || row.MinCount <= 0) return;
        if (Drawn != null) { SetBoard(false); return; }
        host.Invoke(root, "setIngredientLapenshardCount", GetIngredientCountText(IngredientTotal, row.MinCount));
    }

    /// <summary>UpdateIngredientData: the rows again, then the count.</summary>
    void UpdateIngredientData()
    {
        if (slotItems.Count == 0 || slotKinds.Count == 0) return;
        if (Drawn != null) { SetBoard(false); return; }
        host.Invoke(root, "setIngredientData", host.Obj(("ingredient", IngredientRows())));
        UpdateIngredientCount();
    }

    /// <summary>ShowUpgradeResult: the "result" frame and the movie's upgradeComplete, then the source is dropped.</summary>
    void ShowUpgradeResult(bool success)
    {
        if (body == null && Drawn == null || panelSource == null) return;
        if (Drawn != null)
        {
            Ended(success);
            Drawn.Show(Board, true);
            return;
        }
        Board = LapenBoard.Empty;
        host.Invoke(body, "gotoAndPlay", "result");
        var m = Owner.Model;
        var row = m.Tables.Lapenshards.Get(panelSource.ItemId);
        if (row == null || row.Next == 0) return;
        var members = new List<(string, object)> { ("success", success) };
        var next = Item.Create(m.Tables.Items, row.Next, Rank(row.Next));
        if (next != null)
        {
            SetInfoSlot(SuccessSlot, next);
            members.Add(("successSlotBindID", SuccessSlot));
            members.Add(("successItemName", RankColored(next.ItemId, next.Rarity)));
        }
        members.Add(("limitLevel", success && (m.Tables.Lapenshards.Get(row.Next)?.Next ?? 0) == 0 ? 1 : 0));
        var src = Item.Create(m.Tables.Items, panelSource.ItemId, Rank(panelSource.ItemId));
        if (src != null)
        {
            SetInfoSlot(FailSlot, src);
            members.Add(("failSlotBindID", FailSlot));
            members.Add(("failItemName", RankColored(src.ItemId, src.Rarity)));
        }
        host.Push(SuccessSlot);
        host.Push(FailSlot);
        host.Invoke(root, "upgradeComplete", host.Obj(members.ToArray()));
        panelSource = null;
        ClearSource();
    }

    // ---- bindings ---------------------------------------------------------------------------------------------

    public override IEnumerable<string> GetBagSlotBindings(string bag) =>
        bag == SourceBag ? Enumerable.Range(0, sourceItems.Count).Select(i => Idx(SourceBag, i))
        : bag == IngredientBag ? Enumerable.Range(0, ingredientItems.Count).Select(i => Idx(IngredientBag, i))
        : bag == SlotBag ? Enumerable.Range(0, slotItems.Count).Select(i => Idx(SlotBag, i)) : Array.Empty<string>();

    /// <summary>The item a name binds, and the icon type its slot is built with.</summary>
    Item Resolve(string name, out int style, out int tipFlags)
    {
        style = BagSlotFlags; tipFlags = 0x20;
        if (ParseIdx(name, SourceBag, out int i)) return i < sourceItems.Count ? sourceItems[i] : null;
        if (ParseIdx(name, IngredientBag, out i)) return i < ingredientItems.Count ? ingredientItems[i] : null;
        if (ParseIdx(name, SlotBag, out i)) { style = SlotBagStyle; tipFlags = InfoSlotFlags; return i < slotItems.Count ? slotItems[i] : null; }
        if (infoSlots.TryGetValue(name, out var info)) { style = info.IconType; tipFlags = info.Flags; return info.Item; }
        return null;
    }

    public override object GetBinding(string name)
    {
        var slot = new List<(string, object)>();
        return SlotMembers(name, slot) ? host?.Obj(slot.ToArray()) : null;
    }

    internal override Item ItemAt(string binding) => Owner?.Model == null ? null : Resolve(binding, out _, out _);

    internal override bool SlotMembers(string name, List<(string, object)> slot)
    {
        if (Owner?.Model == null) return false;
        var item = Resolve(name, out int style, out _);
        if (item == null) return false;
        var m = Owner.Model;
        if (!ItemSlot.Build(slot, item, m.HasLocalPlayer, style, m, m.ItemSlotSources)) return false;
        bool bag = style == BagSlotFlags;
        if (bag)
        {
            // LapenshardSlot::vfunc_8 (lapenshardslot.cpp:348): the count, disable, seal and equip marks of a bag item
            slot.RemoveAll(p => p.Item1 == "itemCount");
            slot.Add(("itemCount", item.Count));
            if (item.Count == 0) slot.Add(("disable", 1));
            if (item.HasFlags(2)) slot.Add(("itemSeal", 1));
            if (item.IsEquipped) slot.Add(("itemEquip", 1));
        }
        else if (infoSlots.ContainsKey(name) && item.IsEquipped) slot.Add(("itemEquip", 1));      // SlotFn: uid 0 is SetItemEquip(1)
        return true;
    }

    public override IDictionary<string, object> GetSlotTooltip(string name)
    {
        if (Owner?.Model == null) return null;
        var item = Resolve(name, out _, out int flags);
        if (item == null) return ParseIdx(name, SourceBag, out _) || ParseIdx(name, IngredientBag, out _) || ParseIdx(name, SlotBag, out _) || infoSlots.ContainsKey(name) ? new AsTooltip() : null;
        var tip = new ItemTooltip(Owner.Model, flags) { Localize = k => host?.Player.Translate?.Invoke(k) ?? k };
        return tip.Fill(item) ? tip.Data : new AsTooltip();
    }

    /// <summary>The panels' vfunc_8 callbacks (the tab's vfunc_6 runs them before its own, ignoring what they return).</summary>
    void PanelCallback(string name, object[] args)
    {
        if (Is(name, SelectSourceItemCall) && State <= 1 && args is { Length: > 0 })
            SelectSourceItem((int)Rt.ToInt32(args[0]));
        else if (Is(name, SelectIngredientItemCall) && State == 1 && args is { Length: > 0 })
            SelectIngredientItem((int)Rt.ToInt32(args[0]));
    }
}
