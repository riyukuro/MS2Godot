using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

[Flags]
public enum CashChange { Tab = 1, Products = 2, Basket = 4, Storage = 8, Cash = 16, Banners = 32, All = 63 }

/// <summary>A product of the cash shop as its lists show it. <paramref name="Number"/> is what a press on it reports.</summary>
public sealed record CashRow(int Id, string Number, string Name, string Icon, int SaleTag, string Price, string Before, bool Limited, bool SoldOut)
{
    /// <summary>All that may be sold of it are gone.</summary>
    public bool Gone => Limited && SoldOut;
}

/// <summary>What the Korean cash shop shows and what a press reports, for the window with a mouse and for the phone's page: the products of its
/// three shelves, the basket, and the storage of what was bought. All that is asked for goes through <see cref="CashShopDialogController"/>.</summary>
public sealed class CashShopView : WindowView
{
    public const int Columns = 6, Shelves = 3;

    public Action<CashChange> Moved = static _ => { };

    // ---- the shelves

    readonly CashRow[] products = new CashRow[Columns * Shelves];
    readonly bool[] empty = [true, true, true];
    /// <summary>The product at a place of the shelves; the first place holds the shop's own picture and never one.</summary>
    public CashRow At(int place) => (uint)place < (uint)products.Length ? products[place] : null;
    public bool IsEmpty(int shelf) => empty[shelf];
    public void ShowEmpty(int shelf, bool none) => empty[shelf] = none;
    /// <summary>The products by their places, null an empty one.</summary>
    public void ShowProducts(IReadOnlyList<CashRow> rows)
    {
        for (int i = 0; i < products.Length; i++) products[i] = i < rows.Count ? rows[i] : null;
        Moved(CashChange.Products);
    }

    /// <summary>The basket shows instead of the shelves.</summary>
    public bool BasketShown { get; private set; }
    public void PickTab(bool basket)
    {
        if (BasketShown == basket) return;
        BasketShown = basket;
        Moved(CashChange.Tab);
    }

    // ---- the basket

    readonly List<CashRow> basket = new();
    readonly HashSet<int> ticked = new();
    public IReadOnlyList<CashRow> Basket => basket;
    public bool IsTicked(CashRow r) => ticked.Contains(r.Id);
    public int Ticked => ticked.Count;
    public bool AllTicked => basket.Count > 0 && ticked.Count == basket.Count;
    public void ShowBasket(IReadOnlyList<CashRow> rows)
    {
        basket.Clear();
        basket.AddRange(rows);
        ticked.RemoveWhere(id => !basket.Exists(r => r.Id == id));
        Moved(CashChange.Basket);
    }
    public void PickTick(CashRow r)
    {
        if (!ticked.Remove(r.Id)) ticked.Add(r.Id);
        Moved(CashChange.Basket);
    }
    public void PickAll()
    {
        bool all = !AllTicked;
        ticked.Clear();
        if (all) foreach (var r in basket) ticked.Add(r.Id);
        Moved(CashChange.Basket);
    }

    /// <summary>A window in the place of <paramref name="was"/> begins where that one stood.</summary>
    public void Resume(CashShopView was)
    {
        ticked.UnionWith(was.ticked.Where(id => basket.Exists(r => r.Id == id)));
        PickTab(was.BasketShown);
        Moved(CashChange.Basket);
    }

    // ---- the storage

    public IReadOnlyList<ItemInfoSlot> Storage { get; private set; } = [];
    public void ShowStorage(IReadOnlyList<ItemInfoSlot> slots) { Storage = slots; Moved(CashChange.Storage); }
    public ItemInfoSlot Held(int slot) => (uint)slot < (uint)Storage.Count ? Storage[slot] : null;
    public int Page { get; private set; } = 1;
    public bool HasBefore { get; private set; }
    public bool HasNext { get; private set; }
    public void ShowPage(int page, bool before, bool next) { (Page, HasBefore, HasNext) = (page, before, next); Moved(CashChange.Storage); }

    public long Cash { get; private set; }
    public void ShowCash(long amount) { Cash = amount; Moved(CashChange.Cash); }
    /// <summary>The button for more cash can be used. It is grey in the last Korean version, which sold no more; the global one has it on.</summary>
    public bool CanCharge { get; set; }

    // ---- the banners

    readonly string[] banners = ["", ""];
    /// <summary>The picture of the banner at the left (0) or the right (1), empty for none.</summary>
    public string Banner(int side) => banners[side];
    public void ShowBanner(int side, string path) { banners[side] = path ?? ""; Moved(CashChange.Banners); }

    // ---- what a press reports

    /// <summary>Opens the bill of one product; nothing is bought before that is agreed to.</summary>
    public void PickBuy(CashRow r) { if (!r.Gone) Tell("onBuyProduct", r.Number); }
    public void PickToBasket(CashRow r) => Tell("onBasket", r.Number);
    public void PickLink(CashRow r) => Tell("OnUseLink", r.Number);
    public void PickRemove(CashRow r) => Tell("onClickRemoveBasketItem", r.Number);
    public void PickBuyTicked()
    {
        var some = basket.Where(IsTicked).ToList();
        if (some.Count > 0) Tell("onBuyBasketAll", string.Join(',', some.Select(static r => r.Number)));
    }
    public void PickBanner(int side) => Tell(side == 0 ? "onBannerL" : "onBannerR");
    public void PickCharge() { if (CanCharge) Tell("onChargeCash"); }
    public void PickBefore() { if (HasBefore) Tell("onPrevPage"); }
    public void PickNext() { if (HasNext) Tell("onNextPage"); }
    /// <summary>A double click (0) or the right button (1) on what the storage holds.</summary>
    public void UseSlot(int slot, int button) { if (Held(slot) is { } s) Tell("notifySlotUse", s.Name, button); }
}
