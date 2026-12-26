using System.Globalization;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>Ours: a take-back is sent once, what it is about stays as it is until the server has answered, and what the window shows when the
/// engine draws it.</summary>
public sealed partial class ItemMergeRevertDialogController
{
    /// <summary>The item whose take-back is sent and not answered, 0 for none.</summary>
    long asked;
    public bool InFlight => asked != 0;
    /// <summary>A merge waits for its answer: its refusal would look like this window's.</summary>
    public Func<bool> OtherInFlight = static () => false;

    /// <summary>What another look of the window goes on with. Nothing is sent again.</summary>
    public sealed record Held(long Scroll, long Item, long Asked);
    public Held Unanswered => new(ScrollUid, Picked?.Uid ?? 0, asked);
    readonly Held takeOver;
    /// <summary>What the window goes on with when it is opened once more in another look.</summary>
    public Held TakeOver { get => takeOver; init { takeOver = value; ScrollUid = value.Scroll; } }

    void SendRevert(long uid)
    {
        if (closing || InFlight || OtherInFlight() || Find(uid) is not { } item || CheckItem(item) != CheckOk) return;
        asked = item.Uid;
        Send(ItemMergeRequest.Revert(ScrollUid, item.Uid));
        Refresh();
    }

    /// <summary>The server refused what was sent: it says why, and the button can be pressed again. The original says nothing of it when
    /// the merge window is not open.</summary>
    public void ShowRefused(int error)
    {
        if (closing || !InFlight) return;
        asked = 0;
        if (ItemMergeOptionDialogController.ErrorKey(error) is { } key) Notice(T(key));
        BagChanged();
        if (!closing && Picked != null) ShowItem(Picked);
    }

    /// <summary>The bag has changed: without its scroll the window goes, and an item that is gone or can no longer be taken back leaves
    /// it. While an answer is under way nothing moves.</summary>
    public void BagChanged()
    {
        if (closing || IsClosed || InFlight) return;
        if (Find(ScrollUid) == null) { Close(); return; }
        if (Picked == null) { Refresh(); return; }
        if (Find(Picked.Uid) is not { } item || CheckItem(item) != CheckOk) ShowEmpty();
        else if (item != Picked) ShowItem(item);
    }

    /// <summary>The merge window's request has ended, or that window has gone: the button is this window's again.</summary>
    public void OtherEnded()
    {
        BagChanged();
        if (!closing && !IsClosed) Refresh();
    }

    /// <summary>The item was taken back but is not in the bag any more: there is nothing left to show, and nothing to wait for.</summary>
    public void RevertedGone(long uid)
    {
        if (!closing && InFlight && asked == uid) Close();
    }

    // ---- drawn by the engine

    public override ScrollPlan Plan => ScrollPlan.TakeBack;
    protected override (int Slot, int Tooltip) ItemFlags => (SlotFlags, TooltipFlags);
    protected override Item SlotItem(string binding) => binding == TypeName ? Picked : null;
    protected override bool Fits(Item item) => CheckItem(item) == CheckOk;

    public override void Press() => SendRevert(Picked?.Uid ?? 0);
    public override void TakeOut(string binding) { if (binding == TypeName) RemoveFromSlot(); }
    public override void Pick(long uid)
    {
        if (uid == Picked?.Uid) RemoveFromSlot();
        else if (Find(uid) is { } item) UseFromInventory(item);
    }

    protected override ScrollBoard Board()
    {
        string price = Money(LastPrice);
        return new ScrollBoard
        {
            Page = Picked == null ? 0 : 1, Title = "$s_item_merge_revert_title", Item = Picked?.Uid ?? 0, ItemName = Picked == null ? "" : ColoredName(Picked),
            Slots = [new(TypeName, Picked == null ? "" : ColoredName(Picked))],
            Texts = Picked == null ? [("m_notify", "$s_item_merge_revert_puton"), ("m_warning", "$s_item_merge_revert_warn")]
                : [("m_optionBefore", OptionText), ("m_optionAfter", $"<FONT color='#ff5f5f'>{OptionText}</FONT>"), ("m_warning", "$s_item_merge_revert_warn")],
            Label = "$s_item_merge_revert_ok", Price = price,
            Fee = Picked == null ? null : ClientFormat.Format(T("s_item_merge_option_consume_meso"), price),
            On = Picked != null && CheckItem(Picked) == CheckOk && !OtherInFlight(), Waiting = InFlight,
        };
    }
}
