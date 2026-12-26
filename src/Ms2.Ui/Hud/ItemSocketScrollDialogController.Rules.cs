using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Ours: sockets are opened once for each press, and what the window shows when the engine draws it.</summary>
public sealed partial class ItemSocketScrollDialogController
{
    public override ScrollPlan Plan => ScrollPlan.Socket;
    /// <summary>The chance, and what the item will have, for the item that is in.</summary>
    (string Chance, string Result) said = ("", "");

    protected override long Used => ScrollUid;
    protected override Item Inside => SlotItem;
    protected override Item InBag(long uid) => FindItem(uid);
    protected override void Offer(long uid) => Drop(uid);
    protected override void Empty() => RemoveFromSlot(Slot);
    protected override (int Slot, int Tooltip) ItemFlags => (SlotFlags, TipFlags);
    protected override Item ItemIn(string binding) => slotRegistered && binding == Slot ? SlotItem : null;
    protected override bool Fits(Item item) => Row(FindItem(ScrollUid)) is { } row && ItemSocketScroll.Check(item, row, Model.IsFeatureEnabled) == ItemSocketScroll.Ok;

    public override void Press() => OnClickAction();

    protected override ScrollBoard Board()
    {
        if (FindItem(ScrollUid) is not { Data: not null } scroll) return Finished || InFlight ? last : null;
        bool empty = SlotItem == null;
        string name = empty ? "" : ColoredName(SlotItem);
        var row = Row(scroll);
        return last = new ScrollBoard
        {
            Title = "$s_itemsocket_scroll_title", Item = SlotItem?.Uid ?? 0, ItemName = name, Slots = [new(Slot)],
            Texts =
            [
                ("m_putonMsg", empty ? "$s_itemsocket_scroll_msg_puton" : ""), ("m_limit", ""), ("m_limit2", empty ? LimitNotice(row) : ""), ("m_itemName", name),
                ("m_successProb", empty ? "" : said.Chance), ("m_result", empty ? "" : said.Result), ("m_desc", Description(scroll, row)),
            ],
            Label = "$s_itemsocket_scroll_btn_action", On = !empty, Waiting = Holding,
        };
    }

    /// <summary>What was shown while the scroll was there: the server takes it before the answer comes.</summary>
    ScrollBoard last;
}
