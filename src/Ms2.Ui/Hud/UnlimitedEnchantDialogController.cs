using System.Globalization;
using Maple2.PacketLib.Tools;
using Ms2.Avm2;
using Ms2.Net;
using Ms2.Quest;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Items;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// The unlimited enchant window, UIUnlimitedEnchantDialog (uiunlimitedenchantdialog.cpp, UI id 0x4f97, type name
/// "UnlimitedEnchantDialog"). The item bag holds the items that can take an unlimited enchant (<see cref="CheckItem"/>); a pick
/// ("OnSelect", or "OnRetry") asks the server for the preview (LimitBreak mode 0), which shows the item as it would be, its
/// ingredients and the fee; "OnEnchant" sends mode 1, and the answer reads the new item into the held one and refreshes the bag.
/// </summary>
public sealed class UnlimitedEnchantDialogController : UiController, IBoardController
{
    public override string Movie => "uiunlimitedenchantdialog";
    protected override bool TweenEnabled => Native == null;   // a drawn window opens at once; UIUnlimitedEnchantDialog ctor: SetTweenEnabled(1) (uiunlimitedenchantdialog.cpp:120)
    /// <summary>The ctor's m_2c = 0x1b.</summary>
    public override int LoadLayer => CommonDepth.CinematicDialog;
    protected override string EntityMethod => "alignment";
    public override string TypeName => Name;
    public override bool KeysWhileTextFocused => true;   // FUN_1422dc3b0(1) in the ctor (uiunlimitedenchantdialog.cpp:119)

    /// <summary>GetTypeName (@0x140fb5de0).</summary>
    public const string Name = "UnlimitedEnchantDialog";
    public const int UiId = 0x4f97;
    /// <summary>CreateItemSlotBag's bag name (the type name).</summary>
    public const string Bag = Name;
    /// <summary>The bag's icon type and flags (CreateItemSlotBag 0x535, 8); the binder drops 0x10 from the icon type.</summary>
    public const int IconType = 0x535, Flags = 8, BinderIconType = IconType & ~0x10;
    /// <summary>The fee per missing unit of a tag 0x60 ingredient (FUN_140fb6310).</summary>
    public const int FeePerUnit = 1000, MesoTag = 0x60;

    /// <summary>CheckItem's answers (Unk_UnlimitedEnchantError): 0 fine, 1 not an item that takes it, 5 at the max grade; the
    /// server's errors 2 (ingredients), 3 (mesos) and 4 (system) share the notice switch.</summary>
    public const int Ok = 0, InvalidItem = 1, LackIngredient = 2, LackMeso = 3, SystemError = 4, MaxGrade = 5;

    /// <summary>FindTalkCinematic(0x4e40)->GetLowerCutGlobalY and GetIllustGlobalX (vfunc_43): -1 without the talk window.</summary>
    public Func<int> LowerCutGlobalY = () => -1, IllustGlobalX = () => -1;
    public Action<IOutPacket> Send = _ => { };
    /// <summary>FUN_1419be700: the inventory's item of the uid, else the worn one.</summary>
    public Func<long, Item> FindItem = _ => null;
    /// <summary>GetItemUidsInCategory(0) and CollectShownItemsInLayer(list, 0).</summary>
    public Func<int, IEnumerable<Item>> BagItems = _ => Array.Empty<Item>();
    public Func<IEnumerable<Item>> WornItems = () => Array.Empty<Item>();
    /// <summary>GetItemCountByTag(tag, 0).</summary>
    public Func<int, int> CountByTag = _ => 0;
    /// <summary>The server's protocol, for the item bodies.</summary>
    public ProtocolProfile Profile = ProtocolProfile.Kms2525;
    /// <summary>The client reads the result into the shared CItem; here the held item's record is replaced.</summary>
    public Action<Item> Store = _ => { };
    /// <summary>ShowSystemNotice(text, 1, 1).</summary>
    public event Action<string> NoticeText;
    /// <summary>The inventory's AddFlags(7) (the inventory dialog 0x4e2d redraws).</summary>
    public event Action InventoryRefresh;
    /// <summary>vfunc_67's UITalkManager::SendNpcTalkMode0 (the talk the open began ends).</summary>
    public event Action TalkEnd;

    readonly List<Item> items = new();                 // m_items
    readonly List<string> bagSlots = new();
    ItemSlotBinder binder;                             // m_binder
    bool closing, bagMoved, shownDone;
    LimitBreakPacket shownInfo;                        // the materials and the price the board stands on

    /// <summary>The window the engine draws instead of the movie, null for the movie.</summary>
    public IBoardWindow Native { get; set; }
    BoardKind IBoardController.Board => BoardKind.LimitBreak;
    void IBoardController.ChooseItem(long uid) => SendLimitBreak(0, uid);
    void IBoardController.PayFor(long uid) => SendLimitBreak(1, uid);
    void IBoardController.NextAfter(long uid) => SendLimitBreak(0, uid);
    string IBoardController.ButtonLabel(bool done) => done ? "$s_unlimited_enchant_dialog_retry" : "$s_unlimited_enchant_dialog_enchant";

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && (Native?.StepBack() == true || base.EscapeKey());

    // ---- what the server still has to answer

    /// <summary>Milliseconds after which an item that was only chosen no longer holds the window. A payment has no such end.</summary>
    public const int AnswerMs = 1000;
    public Func<long> Clock { get; set; } = () => Environment.TickCount64;
    /// <summary>The items whose preview is out, in the order they were asked.</summary>
    readonly List<long> asks = new();
    long askedAt;
    /// <summary>The item whose limit break is out, 0 for none.</summary>
    public long Paying { get; private set; }

    bool Asking => asks.Count > 0 && Clock() - askedAt < AnswerMs;

    /// <summary>What a drawn window waits for.</summary>
    public BoardWait Waits => Paying != 0 ? BoardWait.Pay : Asking ? BoardWait.Choose : BoardWait.None;

    /// <summary>What another look of the window goes on with: the board as it stood, and the payment that is out.</summary>
    public sealed record Held(Item Target, Item Preview, LimitBreakPacket Info, long Paying, long Asked);

    /// <summary>What to hand to the window that takes this one's place, null for nothing.</summary>
    public Held Unanswered
    {
        get
        {
            bool board = Target != null && !shownDone;
            long asked = asks.Count > 0 ? asks[^1] : shownDone ? Target?.Uid ?? 0 : 0;
            return board || asked != 0 ? new Held(board ? Target : null, board ? Preview : null, board ? shownInfo : null, Paying, asked) : null;
        }
    }

    /// <summary>What the window goes on with when it is opened once more in another look: nothing is paid again.</summary>
    public Held TakeOver { get; init; }

    /// <summary>The window closes only to be drawn in another look: the talk goes on.</summary>
    public bool Redrawn { get; set; }

    /// <summary>The movie is gone, by a close or without one: what the window follows is let go here.</summary>
    public event Action Gone;
    protected internal override void OnUnload() => Gone?.Invoke();

    void Resume(Held held)
    {
        if (held.Target != null && FindItem(held.Target.Uid) is { } target)
        {
            Paying = held.Paying;
            ShowBoard(target, held.Preview, held.Info);
        }
        if (Paying == 0 && held.Asked != 0 && FirstItem == 0) FirstItem = held.Asked;
    }

    /// <summary>The last preview: the target, the made item, and the fee.</summary>
    public Item Target { get; private set; }
    public Item Preview { get; private set; }
    public long Fee { get; private set; }
    /// <summary>The items of the bag (m_items).</summary>
    public IReadOnlyList<Item> Items => items;

    string T(string key) => Model?.Tables.Common(key) ?? "";
    string Fmt(string key, params object[] a) => ClientFormat.Format(T(key), a);
    static long ParseUid(object a) => unchecked((long)Ms2.Formats.World.ReservedWords.ParseUInt64(a?.ToString() ?? ""));
    object ItemBag => Host?.Entity == null ? null : Host.Child("m_itemBag");

    // ---- load / close -----------------------------------------------------------------------------------------------

    /// <summary>OnLoadComplete (@0x140fb5ee0): UIDialog's, then the bag.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        binder = new ItemSlotBinder(Model, Name) { IconType = BinderIconType, Flags = Flags };
        Native?.Start();
        FillItemBag();
        if (TakeOver is { } held) Resume(held);
        PickFirst();
    }

    /// <summary>The item the window is opened for from the phone bag: it is picked as soon as the window can take one, as a click on it
    /// in the window's own list would. 0 for none.</summary>
    public long FirstItem;

    /// <summary>Picks an item from outside the window, now or when it is ready for one.</summary>
    public void Pick(long uid) { FirstItem = uid; PickFirst(); }

    void PickFirst()
    {
        if (FirstItem == 0 || Paying != 0 || Host?.Entity == null || closing) return;
        long uid = FirstItem;
        FirstItem = 0;
        // a row that gets selected asks by itself ("OnSelect")
        if (Native == null && items.Exists(i => i?.Uid == uid)) Reselect(uid); else SendLimitBreak(0, uid);
    }

    /// <summary>vfunc_67 (@0x140fb5e50): the bag destroyed, UIDialog's close, then SendNpcTalkMode0.</summary>
    public override void Close()
    {
        if (closing) return;
        closing = true;
        DestroyBag();
        binder?.Clear();
        items.Clear();
        Target = Preview = null;
        shownInfo = null;
        asks.Clear();
        base.Close();
        if (!Redrawn) TalkEnd?.Invoke();
    }

    // ---- the bag ----------------------------------------------------------------------------------------------------

    /// <summary>FillItemBag (@0x140fb6ed0): the category 0 items, then the shown worn items of layer 0, that
    /// <see cref="CheckItem"/> passes, as the bag (CreateItemSlotBag 0x535, 8); the list unselected, cleaned up, given the bag id
    /// and redrawn.</summary>
    public void FillItemBag()
    {
        if (Model == null || closing) return;
        items.Clear();
        items.AddRange(Takeable());
        DestroyBag();
        for (int i = 0; i < items.Count; i++)
        {
            string name = Bag + "." + i.ToString(CultureInfo.InvariantCulture);
            Model.ItemSlots[name] = new ItemInfoSlot(name, items[i], i, IconType, Flags);
            bagSlots.Add(name);
        }
        if (Native != null) { Native.SetItems(bagSlots); return; }
        if (ItemBag is not { } bag) return;
        Host.Set(bag, "selectedIndex", -1);
        if (Host.Get(bag, "dataProvider") is { } dp && !Rt.IsNullish(dp)) Host.Invoke(dp, "cleanUp");   // FUN_1422dd1d0
        Host.Set(bag, "bagId", Bag);
        Host.Invoke(bag, "invalidate");                                                                  // vfunc_24(true)
        Host.Invoke(bag, "validateNow");
    }

    /// <summary>The bag has changed while the window is open: the list and what is held of the materials follow it, and an item that is
    /// gone leaves the board; not while a payment is out. The client's window keeps its first list.</summary>
    public void BagChanged()
    {
        if (Host?.Entity == null || closing) return;
        bagMoved = true;
        if (Paying == 0) TakeBag();
    }

    void TakeBag()
    {
        bagMoved = false;
        var was = new List<Item>(items);
        var now = Takeable();
        bool same = was.Count == now.Count;
        for (int i = 0; same && i < now.Count; i++) same = ReferenceEquals(was[i], now[i]);
        if (!same) FillItemBag();
        if (Target == null || shownDone) return;
        if (FindItem(Target.Uid) is not { } held || CheckItem(held) != Ok)
        {
            Target = Preview = null;
            shownInfo = null;
            Fee = 0;
            binder.Clear();
            Native?.Reset();
        }
        else if (Native != null) Native.Update(Info(held, Preview, shownInfo));
    }

    List<Item> Takeable()
    {
        var list = new List<Item>();
        foreach (var i in BagItems(0)) if (i != null && CheckItem(i) == Ok) list.Add(i);
        if (Profile?.IsGms2 != true)   // the GMS2 window (@0x1408a0640) lists the inventory only
            foreach (var i in WornItems()) if (i != null && CheckItem(i) == Ok) list.Add(i);
        return list;
    }

    /// <summary>The members of a slot's object for a window the engine draws; false for an empty slot.</summary>
    public bool SlotMembers(string name, List<(string, object)> members) =>
        name != null && Model != null && (bagSlots.Contains(name) || name.StartsWith(Name + "_", StringComparison.Ordinal))
        && Model.ItemSlots.TryGetValue(name, out var slot) && slot.Members(members, Model, Model.ItemSlotSources);

    /// <summary>The item in a slot of the list, 0 for none.</summary>
    public long ItemAt(string binding) =>
        binding != null && bagSlots.Contains(binding) && Model.ItemSlots.TryGetValue(binding, out var slot) ? slot.Item?.Uid ?? 0 : 0;

    void DestroyBag()
    {
        if (Model != null) foreach (var n in bagSlots) Model.UnregisterItemSlot(n);
        bagSlots.Clear();
    }

    /// <summary>FUN_140fb7690: the bag's "update", unselected and redrawn, then the row of <paramref name="uid"/> selected.</summary>
    void Reselect(long uid)
    {
        int selected = -1;
        for (int i = 0; i < items.Count; i++) if (items[i] != null && items[i].Uid == uid) selected = i;
        if (ItemBag is not { } bag) return;
        Host.Invoke(bag, "update");
        Host.Set(bag, "selectedIndex", -1);
        Host.Invoke(bag, "invalidate");
        Host.Invoke(bag, "validateNow");
        if (selected >= 0) Host.Set(bag, "selectedIndex", selected);
    }

    /// <summary>The bag slot of row <paramref name="index"/> holds the held item; a result read into it shows there too.</summary>
    void Rebind(Item item)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i]?.Uid != item.Uid) continue;
            items[i] = item;
            string name = Bag + "." + i.ToString(CultureInfo.InvariantCulture);
            if (Model.ItemSlots.ContainsKey(name)) Model.ItemSlots[name] = new ItemInfoSlot(name, item, i, IconType, Flags);
        }
    }

    public override IEnumerable<string> GetBagSlotBindings(string bag) => bag == Bag ? new List<string>(bagSlots) : Array.Empty<string>();

    public override IDictionary<string, object> GetSlotTooltip(string name)
    {
        if (name != null && Model.ItemSlots.TryGetValue(name, out var slot) && slot.Item != null
            && (bagSlots.Contains(name) || name.StartsWith(Name + "_", StringComparison.Ordinal)))
        {
            var tip = new ItemTooltip(Model, 0x20) { Localize = k => Host.Player.Translate?.Invoke(k) ?? k };
            return tip.Fill(slot.Item) ? tip.Data : new AsTooltip();
        }
        return base.GetSlotTooltip(name);
    }

    // ---- checks and sends -------------------------------------------------------------------------------------------

    /// <summary>CheckItem (@0x140fb7870): no data or an UnlimitedEnchantMaxGrade of 0 is invalid; a plus level of 0 needs the
    /// enchant level at its slot's max grade (CItemEnchantLimitTable::IsMaxGrade); a plus level at the max grade is 5.</summary>
    public int CheckItem(Item item)
    {
        var d = item?.Data;
        if (d == null || d.UnlimitedEnchantMaxGrade == 0) return InvalidItem;
        int level = item.UnlimitedEnchantLevel;                                  // GetPlusLevel
        if (level == 0 && !Model.Tables.ItemOptions.IsMaxGrade(item)) return InvalidItem;
        if (level == d.UnlimitedEnchantMaxGrade) return MaxGrade;
        return Ok;
    }

    /// <summary>SendLimitBreakMode0 (@0x140fb7450) / SendLimitBreakMode1 (@0x140fb7570): a missing item does nothing, a failed
    /// check shows its notice, else LimitBreak of the mode and the item's uid. Nothing is sent while a payment is out, and only the
    /// item whose price stands on the board is paid for.</summary>
    public void SendLimitBreak(byte mode, long uid)
    {
        if (closing || Paying != 0) return;
        if (mode == 0 ? Asking && asks[^1] == uid : Asking || shownDone || Target?.Uid != uid) return;
        var item = FindItem(uid);
        if (item == null) return;
        int error = CheckItem(item);
        if (error != Ok) { ShowError(error); return; }
        if (mode == 1 && asks.Count > 0) mode = 0;                           // a preview never came: this item's is asked for anew first
        if (mode == 0) { asks.Add(item.Uid); askedAt = Clock(); }
        else Paying = item.Uid;
        Send(new LimitBreakRequest(mode, item.Uid));
    }

    /// <summary>vfunc_28 (@0x140fb5f10): UIDialog's first, then "OnEnchant" (mode 1), "OnSelect" and "OnRetry" (mode 0), each
    /// with the uid text of its first argument.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (args.Length == 0) return false;
        switch (name.ToLowerInvariant())
        {
            case "onenchant": SendLimitBreak(1, ParseUid(args[0])); return true;
            case "onselect":
            case "onretry": SendLimitBreak(0, ParseUid(args[0])); return true;
        }
        return false;
    }

    /// <summary>FUN_140fb6c30: the error's system notice; 4 formats the code; others show nothing.</summary>
    public void ShowError(int error)
    {
        string text = error switch
        {
            InvalidItem => T("s_unlimited_enchant_err_invalid_item"),
            LackIngredient => T("s_unlimited_enchant_err_lack_ingredient"),
            LackMeso => T("s_unlimited_enchant_err_lack_meso"),
            MaxGrade => T("s_unlimited_enchant_err_max_unlimited_grade"),
            SystemError => Fmt("s_unlimited_enchant_err_system", error),
            _ => null,
        };
        if (text != null) NoticeText?.Invoke(text);
    }

    // ---- the answers ------------------------------------------------------------------------------------------------

    /// <summary>OnLimitBreak's modes (@0x14173f1a0): 0 the preview, 1 the result, 2 the error. <paramref name="r"/> sits on the item
    /// body of modes 0 and 1.</summary>
    public void OnPacket(LimitBreakPacket p, ByteReader r)
    {
        if (Host?.Entity == null || closing) return;
        switch (p.Mode)
        {
            case LimitBreakPacket.Preview: OnPreview(p, r); break;
            case LimitBreakPacket.Result: OnEnchantResult(p, r); break;
            case LimitBreakPacket.Error:
                // the error names no item: it answers the oldest request
                if (asks.Count > 0) asks.RemoveAt(0); else Paying = 0;
                ShowError(p.Code);
                if (Paying == 0 && bagMoved) TakeBag();
                break;
        }
    }

    /// <summary>
    /// FUN_140fb6310: the held target (none: nothing); a new item of its id and rarity read from the stream (unknown: nothing);
    /// the binder cleared; setData with both bindings and names, the ingredients (each a new item of its id, else its tag's item, at its rank and count
    /// with the have/need text of its tag) and the fee (the missing meso-tag units times 1000, s_itemenchant_fee; on GMS2 the packet's
    /// own price, s_unlimited_enchant_fee, @0x14089fce0).
    /// </summary>
    void OnPreview(LimitBreakPacket p, ByteReader r)
    {
        int asked = asks.LastIndexOf(p.Uid);
        if (asked < 0) return;                                               // nobody waits for it
        asks.RemoveRange(0, asked + 1);
        if (asks.Count > 0 || Paying != 0) return;                           // another item was chosen since, or one is paid for
        var target = FindItem(p.Uid);
        if (target == null) return;
        var table = Model.Tables.Items;
        if (Item.Create(table, target.ItemId, target.Rarity) == null) return;
        var result = InventoryController.ToItem(ItemReader.ReadItem(r, target.ItemId, target.Rarity, Profile), table);
        if (result == null) return;
        ShowBoard(target, result, p);
    }

    void ShowBoard(Item target, Item result, LimitBreakPacket p)
    {
        (Target, Preview, shownInfo, shownDone) = (target, result, p, false);
        var info = Info(target, result, p);
        if (Native != null) { Native.Show(info); return; }
        Host.Invoke("setData", Host.Obj(
            ("targetBinding", info.Binding),
            ("resultBinding", info.ResultBinding),
            ("targetItemName", info.Name),
            ("resultItemName", info.ResultName),
            ("ingredient", info.Lines.ConvertAll(l => (object)Host.Obj(("binding", l.Binding), ("countText", l.Text)))),
            ("fee", info.Fee)));
    }

    /// <summary>The board's slots and texts for the server's preview, with what is held now.</summary>
    BoardInfo Info(Item target, Item result, LimitBreakPacket p)
    {
        binder.Clear();
        var table = Model.Tables.Items;
        var tip = new ItemTooltip(Model, 0);
        var info = new BoardInfo { Uid = target.Uid };
        long fee = p.Fee ?? 0;
        bool isGms2 = Profile?.IsGms2 == true;
        foreach (var ing in p.Ingredients)
        {
            int tag = ItemTags.FromWire(ing.Tag, isGms2);
            int have = CountByTag(tag);
            int id = ing.ItemId != 0 ? ing.ItemId : table.TagItemId(tag);      // CIngredientInfo::GetItemId
            var item = Item.Create(table, id, ItemTooltip.ItemRank(table, id));
            if (item != null)
            {
                item.Count = (uint)ing.Count;                                      // InitWithCount: the count as given
                info.Lines.Add(new BoardLine(binder.BindItem(item), CountText(have, ing.Count)));
            }
            if (!isGms2 && tag == MesoTag && ing.Count > have) fee = (long)(ing.Count - have) * FeePerUnit;
        }
        Fee = fee;
        info.Binding = binder.BindItem(target);
        info.ResultBinding = binder.BindItem(result);
        info.Name = tip.Name(target);
        info.ResultName = tip.Name(result);
        info.Fee = Fmt(isGms2 ? "s_unlimited_enchant_fee" : "s_itemenchant_fee", fee.ToString("N0", CultureInfo.InvariantCulture));   // FUN_1409404f0
        return info;
    }

    /// <summary>GetIngredientCountText(have, need): s_common_cur_max_ingredient, or its _lack form when short.</summary>
    string CountText(int have, int need) =>
        Fmt(have < need ? "s_common_cur_max_ingredient_lack" : "s_common_cur_max_ingredient", have, need);

    /// <summary>OnEnchantResult (@0x140fb6b00): the held item (none: nothing) reads the new body; the movie's "onEnchant", the
    /// inventory's AddFlags(7), then the bag reselects the item (FUN_140fb7690).</summary>
    void OnEnchantResult(LimitBreakPacket p, ByteReader r)
    {
        bool mine = Paying != 0 && p.Uid == Paying;
        if (mine) Paying = 0;
        var held = FindItem(p.Uid);
        if (held == null) return;
        Item updated = held;
        if (held.Record != null)
            updated = InventoryController.ToItem(ItemReader.ReadBodyCopy(r, held.Record, Profile), Model.Tables.Items) ?? held;
        Store(updated);
        Rebind(updated);
        if (mine)
        {
            shownDone = true;
            if (Native != null) Native.Result(); else Host.Invoke("onEnchant");
        }
        InventoryRefresh?.Invoke();
        // the client's window asks at once for the next step and leaves the result; a drawn one shows it until its button is pressed
        if (Native == null) { if (mine) Reselect(p.Uid); return; }
        TakeBag();
        if (mine) AskUnseen(updated);
    }

    /// <summary>The request the client's window sends by itself after each result. A server counts on it and leaves the first one after a
    /// result unanswered, so without it the player's next choice would go unheard. Nobody waits for its answer: the result stays.</summary>
    void AskUnseen(Item item)
    {
        if (CheckItem(item) == Ok) Send(new LimitBreakRequest(0, item.Uid));
    }

    /// <summary>vfunc_43 @0x140fb61e0 (uiunlimitedenchantdialog.cpp:202-219): placed above the talk window's lower cut, beside its illustration
    /// (<see cref="TalkCinematicController.PlaceBesideTalk"/>).</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (CoversStage) { Host.Align(Host.Entity, 5, 0, 0); return; }
        TalkCinematicController.PlaceBesideTalk(Host, LowerCutGlobalY(), IllustGlobalX());
    }
}
