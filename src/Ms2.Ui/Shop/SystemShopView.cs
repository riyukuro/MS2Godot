using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2.Ui.Shop;

/// <summary>What the small window beside someone who fishes or plays shows: a line, its buttons, the bait of a fisher, and whether the
/// time of the automatic fishing or playing is made longer by itself.</summary>
public sealed class SystemShopView : WindowView
{
    public const int Shop = 0, Longer = 1;
    public const string LureLabel = "$s_system_shop_auto_lure";

    public Action Moved = static () => { };
    public string Text { get; private set; } = "";
    readonly string[] labels = ["", ""];
    /// <summary>The words of a button, empty for one that is not there.</summary>
    public string Label(int button) => labels[button];
    public bool HasButton(int button) => labels[button].Length > 0;
    /// <summary>It is a fisher's: it has a place for a bait.</summary>
    public bool Fishing { get; private set; }
    /// <summary>The bait is only used by itself while the fishing goes on by itself: its place comes and goes with that button.</summary>
    public bool HasBait => Fishing && HasButton(Longer);
    /// <summary>The time is made longer by itself until it is called off.</summary>
    public bool Goes { get; private set; }
    public ItemInfoSlot Bait { get; private set; }
    public string NameOf(ItemInfoSlot bait) => Model != null && bait?.Item is { } item ? ItemTooltip.PlainName(Model.Tables, item) : "";

    public void Show(string text, string shop, string longer, bool fishing, bool goes)
    {
        if ((Text, labels[Shop], labels[Longer], Fishing, Goes) == (text, shop, longer, fishing, goes)) return;
        (Text, labels[Shop], labels[Longer], Fishing, Goes) = (text, shop, longer, fishing, goes);
        Moved();
    }
    public void ShowBait(ItemInfoSlot bait) { if (bait == null && Bait == null) return; Bait = bait; Moved(); }

    public void Press(int button) { if (HasButton(button)) Tell("OnShop", button); }

    // ---- for a finger, which drags nothing out of another window

    /// <summary>The baits the player carries that can be used; read when they are asked for.</summary>
    public Func<IReadOnlyList<ItemInfoSlot>> Baits = static () => [];
    /// <summary>Takes the bait of this item, or (0) none.</summary>
    public Action<int> Choose = static _ => { };
}
