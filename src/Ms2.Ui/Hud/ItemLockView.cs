using Ms2.Net.Packets;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What the item lock window shows: the tab, the items that are to be locked or unlocked and whether its button can be pressed. For
/// the window with a mouse and the page of the phone alike.</summary>
public sealed class ItemLockView : WindowView
{
    public const int Lock = 0, Unlock = 1;
    static readonly string[] tabs = ["$s_itemlock_tab_lock", "$s_itemlock_tab_unlock"], buttons = ["$s_itemlock_btn_lock", "$s_itemlock_btn_unlock"], abouts = ["$s_itemlock_lock_desc", "$s_itemlock_unlock_desc"];
    public static string TabLabel(int tab) => tabs[tab];

    public Action Moved = static () => { };

    public int Tab { get; private set; }
    public string About => abouts[Tab];
    public string Button => buttons[Tab];
    /// <summary>The slots, null for an empty one.</summary>
    public IReadOnlyList<ItemInfoSlot> Slots { get; private set; } = new ItemInfoSlot[ItemLockBook.Slots];
    public bool Any { get; private set; }
    /// <summary>The answer to the last press is still out.</summary>
    public bool Waits { get; private set; }
    public bool Ready => Any && !Waits;

    public void Show(int tab, IReadOnlyList<ItemInfoSlot> slots, bool any, bool waits)
    {
        (Tab, Slots, Any, Waits) = (tab, slots, any, waits);
        Moved();
    }

    public long ItemIn(string binding)
    {
        foreach (var s in Slots) if (s != null && s.Name == binding) return s.Item?.Uid ?? 0;
        return 0;
    }

    /// <summary>What the bag's own tooltip says about the item in a slot.</summary>
    public Func<string, IDictionary<string, object>> SlotTip = static _ => null;

    public void PickTab(int tab) { if (tab != Tab && tab is Lock or Unlock) Tell("onChangeTab", tab); }
    public void Press() { if (Ready) Tell(Tab == Lock ? "onItemLock" : "onItemUnLock"); }
    /// <summary>The right button on a slot takes its item out.</summary>
    public void TakeOut(int slot) { if (Slots[slot] is { } s) Tell("notifySlotUse", s.Name, 1); }
    /// <summary>Shift with a click names the item in the chat.</summary>
    public void Link(int slot) { if (Slots[slot] is { } s) Tell("notifySlotShiftClick", s.Name); }
}
