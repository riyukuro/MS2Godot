using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Ours: a scroll is used once for each press, only on the item the server's preview was about, and what the window shows when the
/// engine draws it.</summary>
public sealed partial class EnchantScrollDialogController
{
    /// <summary>What the server said of the item in the window, and the item as it was then.</summary>
    EnchantScrollMessage.Preview said;
    EquipItem of;
    /// <summary>The item that was given to the window and is not in it yet: the server says first what the scroll makes of it. How many
    /// such answers are still to come: one for an item that was taken back or replaced meanwhile is not shown.</summary>
    long wanted;
    int puts;

    sealed record Kept(EnchantScrollMessage.Preview Said, EquipItem Of, long Wanted, int Puts);

    protected override object More => new Kept(said, of, wanted, puts);

    void GoOn(Kept kept)
    {
        (said, of, wanted, puts) = (kept.Said, kept.Of, kept.Wanted, kept.Puts);
        if (Native != null) return;
        WriteScrollInfo();
        OnSlotChanged();
        if (said != null) WritePreview(said);
    }

    bool Expected(long uid)
    {
        if (puts == 0) return !InFlight;                       // of its own accord
        puts--;
        if (uid != wanted) return false;
        wanted = 0;
        return true;
    }

    void Heard(EnchantScrollMessage.Preview p)
    {
        (said, of, wanted) = (p, Book.Find(p.ItemUid), 0);
        DropBox();
    }

    void Nothing() => (said, of, wanted) = (null, null, 0);

    /// <summary>A refusal names no item: while the scroll is being used it is for that, else for the oldest item that was given.</summary>
    void OnRefused(int code)
    {
        if (InFlight) { Refused(); return; }
        if (puts > 0) puts--;
        if (puts == 0) wanted = 0;
        Refresh();
    }

    /// <summary>The scroll has been used on an item: true when it is the one this window asked for, whose box closes it.</summary>
    internal bool Done(long uid, MessageBoxData box)
    {
        if (!Answered(uid)) return false;
        Finish(box, ShowData);
        return true;
    }

    public override ScrollPlan Plan => ScrollPlan.Enchant;
    protected override long Used => Book?.ScrollUid ?? 0;
    protected override Item Inside => SlotItem;
    protected override Item InBag(long uid) => FindItem(uid);
    protected override void Offer(long uid) => Drop(uid);
    protected override (int Slot, int Tooltip) ItemFlags => (SlotFlags, TooltipFlags);
    protected override Item ItemIn(string binding) => binding == Slot ? SlotItem : null;
    protected override void Empty() => Book.RemoveSlotItem();

    /// <summary>What the scroll makes of an item that has changed is asked for again.</summary>
    public override void BagChanged()
    {
        base.BagChanged();
        if (!Holding && wanted == 0 && SlotItem is { } item && !ReferenceEquals(item.Record, of)) Drop(item.Uid);
    }

    protected override void PutIn(Item item)
    {
        if (said == null || !ReferenceEquals(item.Record, of)) Drop(item.Uid);
        else Refresh();
    }

    /// <summary>The server's own test of an item: its level, kind and rank, and a level the scroll still raises.</summary>
    protected override bool Fits(Item item)
    {
        if (Book == null || item.Record is not { } record || item.Data.Type != 1) return false;
        if (item.Data.LevelLimit < Book.LevelMin || item.Data.LevelLimit > Book.LevelMax || !Book.EquipTypes.Contains(item.Data.Subtype) || !Book.Ranks.Contains(item.Rarity)) return false;
        return Book.Type switch
        {
            1 or 2 => record.Enchant.Level < Book.TargetLevel,
            3 => record.Enchant.Level < Book.RandomMax,
            _ => ItemOptionReader.IsDamaged(record, Model),
        };
    }

    public override void Press() => Enchant(Book?.SlotItemUid ?? 0);

    void Enchant(long uid)
    {
        if (Book == null || uid == 0 || uid != Book.SlotItemUid || wanted != 0 || Holding || Asking) return;
        if (FindItem(uid) is not { } item || !Fits(item) || !ReferenceEquals(item.Record, of)) { BagChanged(); return; }
        if (Begins(uid)) Book.Enchant(uid);
    }

    /// <summary>What was shown while the scroll was there: the server takes it before the answer comes.</summary>
    ScrollBoard last;

    protected override ScrollBoard Board()
    {
        if (Book.Find(Book.ScrollUid) is not { } scroll) return Finished || InFlight ? last : null;
        string type = Book.Type switch { 2 => "restore", 3 => "random", _ => "enchant" };
        var board = new ScrollBoard
        {
            Title = "$s_enchantscroll_title_" + type, Label = "$s_enchantscroll_ok", Slots = [new(Slot)], Waiting = Holding, Longest = LimitText(),
        };
        var item = said == null || SlotItem == null ? null : Book.Find(said.ItemUid);
        string desc = ScrollDescription(scroll);
        if (item == null)
            return last = board with
            {
                Item = wanted,
                Texts =
                [
                    ("m_putonMsg", "$s_enchantscroll_ready"), ("m_itemName", ""), ("m_prop", ""), ("m_failDesc", FailDescription()), ("m_resultItemName", ""), ("m_desc", desc), ("m_limit", LimitText()),
                ],
            };
        var made = PreviewData(said);
        string Of(string name) => made?.Find(m => m.Item1 == name).Item2 as string ?? "";
        return last = board with
        {
            Item = said.ItemUid, ItemName = Of("itemName"), On = wanted == 0,
            Texts =
            [
                ("m_putonMsg", ""), ("m_itemName", Of("itemName")), ("m_prop", Of("prop")), ("m_failDesc", ""), ("m_resultItemName", Of("resultItemName")), ("m_desc", desc), ("m_limit", ""),
            ],
            Changes = ChangesOf(item, said).ConvertAll(r => new ScrollChange(r.StatName, r.PrevStat, r.AfterStat)),
        };
    }
}
