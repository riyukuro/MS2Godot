using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Ours: an item is packed once for each press, and what the window shows when the engine draws it.</summary>
public sealed partial class ItemRepackingScrollDialogController
{
    public override ScrollPlan Plan => ScrollPlan.Repack;
    /// <summary>What packing the item takes.</summary>
    string said = "";

    protected override long Used => ScrollUid;
    protected override Item Inside => SlotItem;
    protected override Item InBag(long uid) => FindItem(uid);
    protected override void Offer(long uid) => Drop(uid);
    protected override void Empty() => RemoveFromSlot(Slot);
    protected override (int Slot, int Tooltip) ItemFlags => (SlotFlags, TipFlags);
    protected override Item ItemIn(string binding) => slotRegistered && binding == Slot ? SlotItem : null;
    protected override bool Fits(Item item) =>
        FindItem(ScrollUid) is { Data: not null } scroll && ItemRepackingScroll.Check(item, Row(scroll), Model.IsFeatureEnabled, ServerTime()) == ItemRepackingScroll.Ok;

    public override void Press() => Repack(SlotItem?.Uid ?? 0);

    protected override ScrollBoard Board()
    {
        if (FindItem(ScrollUid) is not { Data: not null } scroll) return Finished || InFlight ? last : null;
        string name = SlotItem == null ? "" : Colored(Tip.Name(SlotItem), SlotItem.Rarity);
        return last = new ScrollBoard
        {
            Title = Tip.Name(scroll), Item = SlotItem?.Uid ?? 0, ItemName = name, Slots = [new(Slot)],
            Texts =
            [
                ("m_putonMsg", SlotItem == null ? "$s_item_repacking_scroll_ready" : ""), ("m_itemName", name), ("m_itemDesc", ""),
                ("m_desc", SlotItem == null ? "" : said), ("m_scrollDesc", Description(Row(scroll))),
            ],
            Label = "$s_item_repacking_scroll_ok", On = SlotItem != null, Waiting = Holding,
        };
    }

    /// <summary>What was shown while the scroll was there: the server takes it before the answer comes.</summary>
    ScrollBoard last;
}
