using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// Ours: each remake is paid once and only for the attributes the question named, a new roll stays on the screen until the player has
/// chosen, whatever happens to the scroll it came from, and what the window shows when the engine draws it.
/// </summary>
public sealed partial class ItemRemakeScrollDialogController
{
    public override ScrollPlan Plan => ScrollPlan.Remake;
    protected override long Used => ScrollUid;
    protected override Item Inside => TargetSlotItem;
    protected override Item InBag(long uid) => FindItem(uid);
    protected override (int Slot, int Tooltip) ItemFlags => (SlotFlags, TipFlags);
    protected override Item ItemIn(string binding) => SlotItem(binding);

    /// <summary>A remake is out, not the choice of a roll.</summary>
    bool rolling;
    /// <summary>The attributes the question on the screen is about: the yes is for these, whatever is marked by then.</summary>
    List<int> wanted;
    readonly SortedSet<int> locks = new();
    /// <summary>The item's attributes can be kept at all; the text they were shown with.</summary>
    bool canLock;
    string shown = "", limit = "", does = "";
    /// <summary>The roll the player has marked: 0 the old one, which the original keeps unless told otherwise, 1 the new one.</summary>
    public int Chosen { get; private set; }

    /// <summary>Nothing goes in or out: an answer is under way, or the player has a roll to choose.</summary>
    bool Fixed => Holding || State == 3;

    void Film(string method, params object[] args) { if (Native == null) Host?.Invoke(method, args); }

    void Forget()
    {
        wanted = null;
        locks.Clear();
        (canLock, rolling, Chosen, shown) = (false, false, 0, "");
    }

    void ClearLocks()
    {
        wanted = null;
        locks.Clear();
    }

    // ---- what goes in

    static bool Keeps(Item item) => item?.Data?.FunctionName == LockPetFunction;
    bool Accepts(Item item) => item != null && FindItem(ScrollUid) is { } scroll && ItemRemakeScroll.Check(item, Row(scroll), Model.Tables.ItemOptions) == ItemRemakeScroll.Ok;
    protected override bool Fits(Item item) => ListedFirst(item) || Accepts(item);
    protected override bool ListedFirst(Item item) => Pet != 0 && Model.IsFeatureEnabled(0x86) && Model.IsFeatureEnabled(0x9b) && Keeps(item);

    protected override bool Has(long uid) => base.Has(uid) || uid == IngredientUid;

    public override void Pick(long uid)
    {
        if (Fixed || Asking || uid == 0) return;
        if (uid == IngredientUid) RemoveFromSlot(IngredientSlot);
        else if (ListedFirst(FindItem(uid))) DropIngredient(uid);
        else base.Pick(uid);
    }

    public override void TakeOut(string binding) { if (!Asking) RemoveFromSlot(binding); }

    protected override void Offer(long uid) => DropTarget(uid);

    protected override void Empty()
    {
        TargetSlotItem = null;
        Host?.Push(Slot);
        OnTargetRemoved();
        Refresh();
    }

    /// <summary>The item in the window and what can be kept of it (OnTargetSlotDrop, :1125, past its checks). The same item with the same
    /// attributes keeps what the player has marked.</summary>
    protected override void PutIn(Item item)
    {
        bool same = State == 2 && Target?.Uid == item.Uid && shown == MainRow(item) + Tip.RemakeOptionText(item, 2, true, out _);
        Take(item);
        if (!same)
        {
            DropBox();
            Film("selectItem", Host.Obj(("itemName", ColoredName(item)), ("maxOptionLockCount", LocksAtOnce > 0 ? 1 : 0)));
            SetStateAndShow(2);
            // the movie counts the pet's lock item from its drop on, which can have been before the pet's
            if (Ingredient != null) Film("selectItemIngredient", Host.Obj(("maxOptionLockCount", LocksAtOnce)));
        }
        Refresh();
    }

    void Take(Item item)
    {
        TargetSlotItem = Target = item;
        Host?.Push(Slot);
    }

    /// <summary>The item that lets attributes of a pet be kept (OnIngredientSlotDrop, :1191, past its checks).</summary>
    void PutBeside(Item item)
    {
        DropBox();
        ClearLocks();
        IngredientSlotItem = Ingredient = item;
        IngredientUid = item.Uid;
        Host.Push(IngredientSlot);
        Film("selectItemIngredient", Host.Obj(("maxOptionLockCount", LocksAtOnce)));
        if (Target != null) SetStateAndShow(2);
        Refresh();
    }

    // ---- what is kept

    /// <summary>How many attributes can be kept at once: one for the item that does it; a pet's says how many, and one is always rolled.</summary>
    int LocksAtOnce => Target == null ? 0
        : Pet != 0 ? Math.Max(0, Math.Min(OptionCount - 1, Ingredient?.Data?.FunctionArgInt(0, 0) ?? 0))
        : LockId(Target) is not 0 and var id && CountByTag(id, LockLevel(Target)) > 0 ? 1 : 0;

    bool Lockable => canLock && Model.IsFeatureEnabled(0x86);

    /// <summary>The page of a pet with a slot for what keeps some of its talents: only where they can be kept (the movie's changeUIPos).</summary>
    bool KeeperShown => Pet != 0 && State == 2 && canLock;

    /// <summary>PetRemakeBlock02: the movie's showOption asks for what is in already only with this feature.</summary>
    const int AskAgainFeature = 0x9c;

    /// <summary>An attribute is kept, or no longer. Where only one can be, another takes its place; else says why it can not be.</summary>
    public override void ToggleLock(int row)
    {
        if (Holding || Asking || State != 2 || !Lockable || (uint)row >= (uint)OptionCount) return;
        if (!locks.Remove(row))
        {
            int most = LocksAtOnce;
            if (OptionCount <= 1 || locks.Count >= most && most != 1) { SayWhyNoLock((uint)locks.Count, (uint)most); return; }
            if (most == 1) locks.Clear();
            locks.Add(row);
        }
        Refresh();
    }

    public override void Choose(int set)
    {
        if (Holding || Asking || State != 3 || set is not (0 or 1) || Chosen == set) return;
        Chosen = set;
        Refresh();
    }

    // ---- what happens meanwhile

    void TurnedDown()
    {
        if (!InFlight) return;
        Refused();
        SetInputEnabled(true);
    }

    /// <summary>The global server says that a remake has failed with the answer of the other window for this: true when it was this one's.</summary>
    public bool RemakeFailed()
    {
        if (closing || !InFlight || !rolling) return false;
        OnPacket(new Ms2.Net.Packets.ChangeAttributesScrollPacket(4) { Code = 0xc }, null);
        return true;
    }

    /// <summary>The item with the new roll is gone, and the choice with it.</summary>
    void Lost()
    {
        DropBox();
        PlainBox(T("s_itemremake_scroll_error_have_not_item"));
        Empty();
        if (FindItem(ScrollUid) == null) Close();
    }

    public override void BagChanged()
    {
        if (Holding || State == 0) return;
        if (IngredientUid != 0 && FindItem(IngredientUid) == null)
        {
            IngredientSlotItem = null;
            OnIngredientRemoved();
            Host?.Push(IngredientSlot);
        }
        switch (State)
        {
            case 3:                                                                   // the scroll can be used up by now: the choice stays
                if (FindItem(Target.Uid) is not { } rolled) { Lost(); return; }
                var before = Rolls().Old;
                Take(rolled);
                if (before != Rolls().Old) ShowSelectOption();
                break;
            case 4:
                if (TargetSlotItem is not { } done) break;
                bool more = FindItem(ScrollUid) != null;
                if (FindItem(done.Uid) is not { } held)
                {
                    if (!more) { Close(); return; }
                    Empty();
                    return;
                }
                if (more != Final || FinalText(done) != FinalText(held)) { ShowComplete(held); return; }
                Take(held);
                if (!more) Target = null;
                break;
            default:
                base.BagChanged();
                if (!closing && locks.Count > LocksAtOnce) { DropBox(); ClearLocks(); }
                break;
        }
        Refresh();
    }

    string FinalText(Item item) => Fmt(Pet != 0 ? "s_itemremake_scroll_pet_final_option" : "s_itemremake_scroll_final_option",
        MainRow(item) + Tip.RemakeOptionText(item, 2, true, out _));

    // ---- another look goes on

    /// <summary>Where the window stood: the state, the new roll and which one is marked, what is kept, and what is out.</summary>
    sealed record Left(int State, Item Option, int Chosen, long Ingredient, int[] Locks, bool Rolling);
    protected override object More => State == 0 ? null : new Left(State, Option, State == 3 ? Marked : 0, IngredientUid, State == 2 ? [.. LockedOptionIndexes()] : [], rolling);

    /// <summary>The roll marked where the player looks: the movie has a mark of its own, in the group of its two rows.</summary>
    int Marked => Native != null ? Chosen
        : Host?.Child("__id1_") is { } row && Host.Get(row, "group") is { } group && Rt.ToInt32(Host.Get(group, "selectedIndex")) == 1 ? 1 : 0;

    void GoOn()
    {
        var left = TakeOver?.More as Left;
        if (left != null && left.Ingredient != 0 && FindItem(left.Ingredient) is { } beside) PutBeside(beside);
        Resume();
        // a roll or its end stays without its scroll as well
        if (left is { State: > 2 } && TargetSlotItem == null && FindItem(TakeOver.Item) is { } item) PutIn(item);
        if (left != null && TargetSlotItem is { } held)
        {
            foreach (int row in left.Locks) Mark(row);
            rolling = left.Rolling;
            if (left.State == 3 && left.Option != null)
            {
                (Option, State, Chosen) = (left.Option, 3, left.Chosen);
                ShowSelectOption();
            }
            else if (left.State == 4) { State = 4; ShowComplete(held); }
            Refresh();
        }
        if (InFlight) SetInputEnabled(false);
    }

    void Mark(int row)
    {
        if (row < 0 || row >= OptionCount) return;
        if (Native != null) locks.Add(row);
        else if (Host.Child("m_option") is { } option && Host.Invoke(option, "getChildByName", "m_lock" + row) is { } sign) Host.Set(sign, "selected", true);
    }

    // ---- what the window shows

    public override void Leave() => RequestClose();
    public override void Press() => OnClickConfirm(Chosen);

    /// <summary>With an attribute to keep, a rare roll to lose or a pet to bind the game asks by itself; another one and the end cost nothing.</summary>
    public override bool AsksFirst => State != 3 && (State != 2 || locks.Count > 0 || Target is { } item
        && (item.Rarity >= 5 && Tip.RemakeHighRollText(item, out bool best) != null && best || Pet != 0 && InventoryController.NeedsBindConfirm(item)));

    protected override ScrollBoard Board()
    {
        string what = Pet != 0 ? "_pet" : "", head = "$s_itemremake_scroll_";
        if (State == 0) return null;
        var board = new ScrollBoard
        {
            Page = KeeperShown ? ScrollPlan.PetPage : State - 1, Title = head + "title" + what, Waiting = Holding, On = State != 1,
            Item = TargetSlotItem?.Uid ?? 0, ItemName = TargetSlotItem == null ? "" : ColoredName(TargetSlotItem),
            Slots = KeeperShown ? [new(Slot), new(IngredientSlot)] : [new(Slot)],
        };
        switch (State)
        {
            case 1:
                return board with { Label = head + "btn_use", Texts = [("m_noticePuton", head + "notice_puton" + what), ("m_limit", limit), ("m_desc", does)] };
            case 2:
                string now = Fmt(Pet != 0 ? "s_itemremake_scroll_pet_cur_option" : "s_itemremake_scroll_cur_option", shown);
                // the movie goes on asking for the pet that is in already
                string over = Pet != 0 && Native is { ListsBag: false } && Model.IsFeatureEnabled(AskAgainFeature) ? head + "notice_pet_ingredient_item" : "";
                return board with
                {
                    Label = head + "btn_modify" + what, Texts = [("m_itemName", board.ItemName), ("m_topNotice", over), ("m_desc", does)],
                    Values = new(now, OptionCount, [.. locks], Lockable && OptionCount > 0),
                };
            case 3:
                var (old, rolled) = Rolls();
                return board with
                {
                    Label = head + "btn_apply" + what,
                    Texts = [("m_itemName", board.ItemName), ("m_topNotice", head + "notice_top_select_option" + what), ("m_bottomNotice", head + "notice_bottom_select_option" + what)],
                    Choice = new(old, RowsOf(Target), rolled, RowsOf(Option), Chosen),
                };
            default:
                return board with
                {
                    Label = head + (Final ? "btn_restart" : "btn_ok"),
                    Texts = [("m_itemName", board.ItemName), ("m_topNotice", ""), ("m_bottomNotice", head + "notice_bottom_complete" + what)],
                    Values = TargetSlotItem is { } done ? new(FinalText(done), RowsOf(done), [], false) : null,
                };
        }
    }

    int RowsOf(Item item)
    {
        Tip.RemakeOptionText(item, 2, true, out int count);
        return count + (MainRow(item).Length > 0 ? 1 : 0);
    }
}
