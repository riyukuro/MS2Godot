using System.Globalization;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Ours: a press exchanges once, for the price the window shows, and what the window shows when the engine draws it.</summary>
public sealed partial class ItemExchangeScrollDialogController
{
    /// <summary>How many are to be made; 0 until the window has been filled.</summary>
    int made;
    /// <summary>The item given to the window that the server has not spoken of yet, and how many such answers are still to come.</summary>
    long wanted;
    int puts;

    /// <summary>The answers still to come of what was asked for by the window before this one: a scroll's window opens without the server,
    /// so its first answers can be for the one before.</summary>
    public int Owed { get; set; }

    public Func<long> ServerTime = static () => 0;

    sealed record Kept(int Made, long Target, IReadOnlyList<MasteryRecipeTable.Ingredient> Ingredients, long Wanted, int Puts, int Owed, ItemExchangeScrollData Row);
    protected override object More => new Kept(Native == null && Row?.Type != ItemExchangeScroll.TypeUpgrade ? MakeCount() : made, TargetUid, Ingredients, wanted, puts, Owed, Row);

    void GoOn()
    {
        if (TakeOver?.More is not Kept k) return;
        Row ??= k.Row;                                         // the scroll may be gone already
        (made, TargetUid, Ingredients, wanted, puts, Owed) = (k.Made, k.Target, k.Ingredients, k.Wanted, k.Puts, k.Owed);
    }

    void LeaveOwed()
    {
        Owed += puts + (InFlight ? 1 : 0);
        (wanted, puts) = (0, 0);
        StartOver();
    }

    bool ForAWindowBefore(ItemExchangePacket p)
    {
        if (Owed == 0 || p.Kind is not (0 or 2)) return false;
        Owed--;
        if (p.Kind == 2 && !closing) Notice(p.Result);
        return true;
    }

    bool Expected(long uid)
    {
        if (puts == 0) return !InFlight;                       // of its own accord
        puts--;
        if (uid != wanted) return false;
        wanted = 0;
        return true;
    }

    /// <summary>A result names nothing: while an exchange is under way it is for that, else for the oldest item that was given.</summary>
    void OnResult(int code)
    {
        bool failed = Notice(code);
        if (InFlight)
        {
            if (failed) Refused();
            else { Answered(AskedFor); Close(); }
            return;
        }
        if (puts > 0) puts--;
        if (puts == 0) wanted = 0;
        Refresh();
    }

    bool Upgrades => Row?.Type == ItemExchangeScroll.TypeUpgrade;
    /// <summary>An exchange can be asked for.</summary>
    bool Ready => Row != null && !Holding && puts == 0 && (!Upgrades || Inside is { } target && Fits(target));

    public override ScrollPlan Plan => (Row ?? FindRow() ?? (TakeOver?.More as Kept)?.Row) switch { { Type: ItemExchangeScroll.TypeUpgrade } => ScrollPlan.Upgrade, { Require.Count: 0 } => ScrollPlan.Alone, _ => ScrollPlan.Exchange };
    protected override long Used => ScrollUid;
    protected override Item Inside => TargetUid == 0 ? null : FindItem(TargetUid);
    protected override Item InBag(long uid) => FindItem(uid);
    protected override (int Slot, int Tooltip) ItemFlags => (SlotFlags, TipFlags);

    /// <summary>The server's own test: the row's item in its rank, not locked, with no gem in it and not enchanted further than the row takes.</summary>
    protected override bool Fits(Item item) =>
        Upgrades && item.ItemId == Row.RequireEquip.Id && (Row.RequireEquip.Rank <= 0 || item.Rarity == Row.RequireEquip.Rank) && !ItemTradeRules.IsLocked(item, ServerTime())
        && item.Record is { } record && record.Enchant.Level <= Row.MaxGrade && !record.Socket.Gems.Any(static g => g != null);

    protected override void Offer(long uid)
    {
        if (Holding || Row == null || FindItem(uid) == null) return;
        (wanted, puts) = (uid, puts + 1);
        Send(new ItemExchangeTargetRequest(ScrollUid, uid));
        Refresh();
    }

    protected override void PutIn(Item item) => Refresh();

    protected override void Empty()
    {
        (TargetUid, wanted, Ingredients) = (0, 0, null);
        foreach (string name in dragOrder) dragKeys[name] = (dragKeys[name].Target, null);
        SetData();
        Refresh();
    }

    public override void BagChanged()
    {
        // the server says nothing of an item it no longer finds
        if (wanted != 0 && FindItem(wanted) == null) (wanted, puts) = (0, Math.Max(0, puts - 1));
        base.BagChanged();
    }

    // ---- how many

    int Most => Math.Max(MaxMakeCount(), 1);

    /// <summary>What does not stack is made one at a time.</summary>
    bool Counts => !Upgrades && Model?.Tables.Items.Get(Row.Exchange.Id) is { SlotMax: > 1 };

    public override void SetCount(int count)
    {
        if (Holding || Row == null || !Counts) return;
        made = Math.Clamp(count, 1, Most);
        Refresh();
    }

    /// <summary>What the window says it costs: when a sale has begun or ended since, the press only shows the other price.</summary>
    long shownPrice;

    public override void Press()
    {
        // the item may have changed since the window looked at it
        if (!Holding && Inside is { } target && !Fits(target)) BagChanged();
        if (!Ready) return;
        int count = Upgrades ? 1 : made;
        if (TotalMeso(count) != shownPrice) { Refresh(); return; }
        SendExchange(count);
    }

    // ---- what it shows

    readonly Dictionary<string, ItemInfoSlot> shown = new();

    public override bool SlotMembers(string binding, List<(string, object)> members) =>
        binding != null && shown.TryGetValue(binding, out var slot) ? Model != null && slot.Members(members, Model, Model.ItemSlotSources) : base.SlotMembers(binding, members);

    public override IDictionary<string, object> TipOf(string binding) =>
        binding != null && shown.TryGetValue(binding, out var slot) ? slot.Tooltip(Model) is { Count: > 0 } tip ? tip : null : base.TipOf(binding);

    const string TargetSlot = "ItemExchangeScrollDialog_drag_0";
    protected override Item ItemIn(string binding) => binding == TargetSlot && Upgrades ? Inside : binding != null && shown.TryGetValue(binding, out var slot) ? slot.Item : null;

    ScrollSlot Shows(int at, Item item, int icon, int flags, string count, string name, string level = "")
    {
        string binding = $"{TypeName}_show_{at}";
        shown[binding] = new ItemInfoSlot(binding, item, 0, icon, flags) { CountText = count };
        return new(binding, name) { Level = level, Shows = ColoredName(item) };
    }

    /// <summary>One of the row's own two items, as it is made of <paramref name="target"/>.</summary>
    ScrollSlot OfRow(int at, ExchangeItemRef r, int count, Item target, bool level)
    {
        var item = Item.Create(Model.Tables.Items, r.Id, r.Rank);
        if (item == null) return new(null);
        item.SetCountClamped(count);
        ItemExchangeScroll.TakeTargetStatus(item, target, Tip.MadeRecord, ItemOptionReader.IsDamaged(target?.Record, Model));
        return Shows(at, item, IconType, level ? 0 : ShownFlags, count == 0 ? "" : count.ToString(CultureInfo.InvariantCulture), ColoredName(item),
            level && item.Data != null ? Fmt("s_itemslot_exchange_level", (uint)item.Data.LevelLimit) : "");
    }

    /// <summary>The scrolls themselves, with how many of them go.</summary>
    ScrollSlot Scrolls(int count)
    {
        var item = Item.Create(Model.Tables.Items, Row.Receipe.Id, Row.Receipe.Rank);
        if (item == null || Row.Receipe.Count == 0) return new(null);
        item.SetCountClamped(0);
        return Shows(0, item, IconType, 0, "", CountText(CountById(Row.Receipe.Id), count * Row.Receipe.Count));
    }

    ScrollSlot Needed(int at, MasteryRecipeTable.Ingredient ing, int count)
    {
        int id = ing.ItemId != 0 ? ing.ItemId : Model.Tables.Items.TagItemId(ing.Tag);
        var item = Item.Create(Model.Tables.Items, id, ItemTooltip.ItemRank(Model.Tables.Items, id));
        return item == null ? new(null) : Shows(at, item, CountedIconType, 0, "", CountText(ItemExchangeScroll.Have(ing, CountById, CountByTag), count * ing.Count));
    }

    protected override ScrollBoard Board()
    {
        if (Row == null) return null;
        shown.Clear();
        if (!Upgrades) made = made == 0 ? DefaultCount(IsGms2, Row.Type == ItemExchangeScroll.TypeExchange, TotalMeso(1), Most) : Math.Clamp(made, 1, Most);
        int count = Upgrades ? 1 : made;
        var target = Inside;
        shownPrice = TotalMeso(count);
        string price = NumberText.MesoText(shownPrice.ToString(CultureInfo.InvariantCulture));
        List<ScrollSlot> slots = [];
        List<(string, string)> texts = [("m_event", SaleText(Sale))];
        if (Upgrades)
        {
            slots.Add(OfRow(0, Row.RequireEquip, 1, target, true) with { Binding = TargetSlot, Shows = null });
            slots.Add(OfRow(1, Row.Exchange, Row.Exchange.Count, target, true));
            if (target == null) texts.AddRange([("m_notify", NotifyText()), ("m_warning", WarningText())]);
        }
        else
        {
            bool trades = Row.Type == ItemExchangeScroll.TypeTrading;
            slots.Add(Scrolls(count));
            slots.Add(OfRow(1, Row.Exchange, Row.Exchange.Count * count, null, false));
            texts.AddRange([("m_tfCount", trades ? "$s_item_exchange_trading_count" : "$s_item_exchange_exchange_count"), ("m_tfExchange", trades ? "$s_item_exchange_trading_item" : "$s_item_exchange_exchange_item"),
                ("m_tfRequire", Row.Require.Count > 0 ? "$s_item_exchange_require_item" : ""),
                ("m_tfCountNotice", Counts ? "" : trades ? "$s_item_exchange_trading_count_notice" : "$s_item_exchange_exchange_count_notice")]);
        }
        var needs = Upgrades ? Ingredients ?? [] : Row.Require;
        for (int i = 0; i < needs.Count; i++) slots.Add(Needed(2 + i, needs[i], count));
        return new ScrollBoard
        {
            Page = Upgrades && target != null ? 1 : 0,
            Title = Row.Type switch { ItemExchangeScroll.TypeUpgrade => "$s_item_exchange_upgrade_title", ItemExchangeScroll.TypeTrading => "$s_item_exchange_trading_title", _ => "$s_item_exchange_title" },
            Item = Upgrades ? wanted != 0 ? wanted : TargetUid : ScrollUid, ItemName = Upgrades ? slots[0].Name : slots[1].Name, Slots = slots, Texts = texts,
            Count = Upgrades ? null : new ScrollCount(count, 1, Most, Counts),
            Label = Row.Type == ItemExchangeScroll.TypeTrading ? "$s_item_exchange_trading" : "$s_item_exchange", Price = price,
            Fee = ClientFormat.Format(T("s_item_merge_option_consume_meso"), price), On = Ready && CanExchange((uint)count), Waiting = Holding,
        };
    }
}
