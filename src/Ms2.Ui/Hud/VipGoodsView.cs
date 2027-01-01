using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>An item that comes with a membership; <paramref name="Place"/> counts from 1 as the data does.</summary>
public sealed record ClubGoodsItem(int Place, Item Item, string Name)
{
    /// <summary>What the slot shows of it.</summary>
    public ItemInfoSlot Slot { get; } = new("VIPGoodsShopDialog", Item, 0, VipGoodsShopDialogController.BonusSlotIconType, 0);
}

/// <summary>A membership on sale. <paramref name="Later"/>: its sale has not begun. <paramref name="OldPrice"/>: the price before a
/// reduction, 0 for none. <paramref name="PriceText"/> has markup.</summary>
public sealed record ClubGoodsRow(int Id, string Name, int SaleTag, bool Later, long OldPrice, long Price, string PriceText, string Period, string Limit,
    IReadOnlyList<ClubGoodsItem> Items);

/// <summary>The shop of the premium club as its window holds it: the memberships on sale, the page of them that shows, and what a press
/// reports. For the window with a mouse and the page of the phone alike.</summary>
public sealed class VipGoodsView : WindowView
{
    public const int OnPage = 4;

    public Action Moved = static () => { };
    /// <summary>The answer to a membership that was paid for is still out.</summary>
    public Func<int, bool> Waiting = static _ => false;
    /// <summary>What the original's tooltips say of an item that comes with a membership and of the club's effect.</summary>
    public Func<int, int, IDictionary<string, object>> ItemTip = static (_, _) => null;
    public Func<IDictionary<string, object>> EffectTip = static () => null;

    public IReadOnlyList<ClubGoodsRow> Rows { get; private set; } = [];
    public string EffectIcon { get; private set; } = "";
    public int Page { get; private set; }
    public int Pages => Math.Max(1, (Rows.Count + OnPage - 1) / OnPage);
    /// <summary>The first membership of the page and the one after its last.</summary>
    public int First => Page * OnPage;
    public int End => Math.Min(Rows.Count, First + OnPage);

    /// <summary>Another list keeps the page that shows, as the original's does, or its last one.</summary>
    public void SetRows(IReadOnlyList<ClubGoodsRow> rows, string effectIcon)
    {
        (Rows, EffectIcon) = (rows, effectIcon);
        Page = Math.Min(Page, Pages - 1);
        Moved();
    }
    public void Again() => Moved();

    public bool Turn(int page)
    {
        page = Math.Clamp(page, 0, Pages - 1);
        if (page == Page) return false;
        Page = page;
        Moved();
        return true;
    }

    public bool CanBuy(int row) => row >= 0 && row < Rows.Count && !Rows[row].Later && !Waiting(Rows[row].Id);
    public void Buy(int row) { if (CanBuy(row)) Tell("onClickBuyGoods", Rows[row].Id); }
}
