using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum CashSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Product, Buy, ToBasket, Home, Basket, Charge, Banner, Slot, Before, Next, Line, Tick, Remove, All, BuyTicked,
}

/// <summary>The Korean cash shop for a mouse, in the places of the original's. What it shows and what a press reports are
/// <see cref="CashShopView"/>'s.</summary>
public sealed class CashShopWindow : PlacedWindow
{
    public const double W = 1354, H = 848;
    /// <summary>The page with the shelves or the basket, and a product on a shelf.</summary>
    public const double PageX = 16, PageY = 260, ShelfX = PageX, ShelfY = PageY + 3, ShelfPitch = 192, ShelfWidth = 912, TileX = 152, TileWidth = 150, TileHeight = 184;
    public const double PriceX = 3, PriceY = 143, PriceWidth = 144, PriceHeight = 38, SmallX = 117, SmallY = 18, SmallSize = 25;
    public const double BannerX = 19, SecondBannerX = 475, BannerY = 71, BannerWidth = 453, BannerHeight = 186;
    public const double HomeX = 947, HomeY = 75, BasketY = 165, TabWidth = 237, TabHeight = 86, ChargeX = 1184, ChargeY = 263, ChargeWidth = 150, ChargeHeight = 56;
    public const double StorageX = 952, StorageY = 482, SlotSize = 60, SlotX = 63, SlotY = 62;
    public const int SlotColumns = 6, SlotRows = 5;
    public const double TurnY = 793, BeforeX = 1087, NextX = 1150, TurnSize = 36;
    public const double LinesX = PageX + 3, LinesY = PageY + 67, LineWidth = 441, LinePitchX = 442, LineHeight = 100, LinePitch = 101, LinesHigh = 504, BarX = PageX + 888, BarWide = 22, Arrow = 22;
    public const double TickX = 8, TickY = 39, TickSize = 24, RemoveX = 409, RemoveY = 9, RemoveSize = 23, LinePriceX = 289, LinePriceY = 54;
    public const double AllX = PageX + 598.4, AllY = PageY + 22.6, AllWidth = 120, AllHeight = 24, BuyAllX = PageX + 725, BuyAllY = PageY + 3, BuyAllWidth = 189;

    static readonly PressSounds sounds = PressSounds.Of(
        (CashSpot.None, "nothing"), (CashSpot.Body, "the panel"), (CashSpot.Bar, "the title bar"), (CashSpot.Track, "the bar's groove"), (CashSpot.Product, "a product"),
        (CashSpot.Line, "a row of the basket"), (CashSpot.Slot, "a slot"));

    public CashShopView View { get; }

    public CashShopWindow(CashShopView view) : base(3)
    {
        View = view;
        view.CentredSize = (W + 2, H + 17);     // the original's has parts that reach further than its frame
        view.Moved = Moved;
        view.Back = CloseOver;
        Lines.Place(LinesX, LinesY, LinePitchX + LineWidth, LinesHigh);
        Lines.Bar.Place(BarX, LinesY, BarWide, Arrow, LinesHigh - 2 * Arrow);
        ShelfRows.Place(ShelfX, ShelfY, ShelfWidth, 2 * ShelfPitch + TileHeight + 4);
        StorageRows.Place(StorageX, StorageY, SlotX * SlotColumns, SlotY * SlotRows);
        Fill();
    }

    public RowList Lines => Lists[0];
    public RowList ShelfRows => Lists[1];
    public RowList StorageRows => Lists[2];
    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 55;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    void Moved(CashChange what)
    {
        if ((what & (CashChange.Tab | CashChange.Basket)) != 0) Fill();
        if ((what & CashChange.Products) != 0) ShelfRows.MarkAll();
        if ((what & CashChange.Basket) != 0) Lines.MarkAll();
        if ((what & CashChange.Storage) != 0) StorageRows.MarkAll();
        Relay(PlacedMarks.States | PlacedMarks.Content | PlacedMarks.Scrolled);
    }

    void Fill()
    {
        Lines.SetRows(View.BasketShown ? (View.Basket.Count + 1) / 2 : 0, LinePitch);
        ShelfRows.SetRows(View.BasketShown ? 0 : CashShopView.Shelves, ShelfPitch);
        StorageRows.SetRows(SlotRows, SlotY);
    }

    public Place? PlaceOf(CashSpot part, int index = 0) => PlaceOf(new PlaceHit((int)part, index));

    static void Put(PlaceList into, CashSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true, bool finger = true) =>
        into.Add((int)part, index, x, y, w, h, thing, off, finger ? FingerHit.Target : FingerHit.None, pad);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < 2; i++) if (View.Banner(i).Length > 0) Put(into, CashSpot.Banner, i, i == 0 ? BannerX : SecondBannerX, BannerY, BannerWidth, BannerHeight);
        Put(into, CashSpot.Home, 0, HomeX, HomeY, TabWidth, TabHeight);
        Put(into, CashSpot.Basket, 0, HomeX, BasketY, TabWidth, TabHeight);
        Put(into, CashSpot.Charge, 0, ChargeX, ChargeY, ChargeWidth, ChargeHeight, off: !View.CanCharge);
        if (View.BasketShown) LayBasket(into); else LayShelves(into);
        into.Begin(2);
        for (int i = 0; i < SlotColumns * SlotRows; i++)
        {
            into.In(i / SlotColumns);
            if (View.Held(i) is not { } held) continue;
            Put(into, CashSpot.Slot, i, StorageX + i % SlotColumns * SlotX, StorageRows.YOf(i / SlotColumns), SlotSize, SlotSize, held.Item?.Data.Id ?? 0);
        }
        into.Begin();
        Put(into, CashSpot.Before, 0, BeforeX, TurnY, TurnSize, TurnSize, off: !View.HasBefore);
        Put(into, CashSpot.Next, 0, NextX, TurnY, TurnSize, TurnSize, off: !View.HasNext);
        Put(into, CashSpot.Close, 0, 1313, 16, 26, 27);
    }

    void LayShelves(PlaceList into)
    {
        into.Begin(1);
        for (int i = 0; i < CashShopView.Columns * CashShopView.Shelves; i++)
        {
            into.In(i / CashShopView.Columns);
            if (View.At(i) is not { } r) continue;
            double x = ShelfX + i % CashShopView.Columns * TileX, y = ShelfRows.YOf(i / CashShopView.Columns);
            Put(into, CashSpot.Product, i, x, y, TileWidth, TileHeight, r.Id, finger: false);
            if (!r.Gone) Put(into, CashSpot.Buy, i, x + PriceX, y + PriceY, PriceWidth, PriceHeight, HashCode.Combine(r.Id, r.Price));
            Put(into, CashSpot.ToBasket, i, x + SmallX, y + SmallY, SmallSize, SmallSize, r.Id);
        }
    }

    void LayBasket(PlaceList into)
    {
        Put(into, CashSpot.All, 0, AllX, AllY, AllWidth, AllHeight);
        Put(into, CashSpot.BuyTicked, 0, BuyAllX, BuyAllY, BuyAllWidth, ChargeHeight, View.Basket.Where(View.IsTicked).Aggregate(0L, static (h, r) => HashCode.Combine(h, r.Id, r.Price)));
        into.Begin(0);
        for (int i = 2 * Lines.First; i < Math.Min(2 * Lines.End, View.Basket.Count); i++)
        {
            into.In(i / 2);
            var r = View.Basket[i];
            double x = LinesX + i % 2 * LinePitchX, y = Lines.YOf(i / 2);
            Put(into, CashSpot.Line, i, x, y, LineWidth, LineHeight, r.Id, pad: false, finger: false);
            Put(into, CashSpot.Tick, i, x + TickX, y + TickY, TickSize, TickSize, r.Id);
            Put(into, CashSpot.Buy, i, x + LinePriceX, y + LinePriceY, PriceWidth, PriceHeight, HashCode.Combine(r.Id, r.Price), off: r.Gone);
            Put(into, CashSpot.Remove, i, x + RemoveX, y + RemoveY, RemoveSize, RemoveSize, r.Id);
        }
    }

    /// <summary>The product of a place that names one.</summary>
    public CashRow RowOf(int index) => !View.BasketShown ? View.At(index) : (uint)index < (uint)View.Basket.Count ? View.Basket[index] : null;

    // ---- the mouse

    PlaceHit last;
    uint lastAt;
    /// <summary>Two clicks on one slot this short after each other are a double click (ms).</summary>
    const uint Twice = 400;

    protected override void Click(PlaceHit hit, bool shift)
    {
        bool twice = hit.Equals(last) && Now() - lastAt < Twice;
        (last, lastAt) = twice ? (default, 0) : (hit, Now());
        int i = hit.Index;
        switch ((CashSpot)hit.Part)
        {
            case CashSpot.Home: View.PickTab(false); break;
            case CashSpot.Basket: View.PickTab(true); break;
            case CashSpot.Banner: View.PickBanner(i); break;
            case CashSpot.Charge: View.PickCharge(); break;
            case CashSpot.Slot: if (twice) View.UseSlot(i, 0); break;
            case CashSpot.Before: View.PickBefore(); break;
            case CashSpot.Next: View.PickNext(); break;
            case CashSpot.All: View.PickAll(); break;
            case CashSpot.BuyTicked: View.PickBuyTicked(); break;
            default:
                if (RowOf(i) is not { } r) break;
                switch ((CashSpot)hit.Part)
                {
                    case CashSpot.Product or CashSpot.Line: if (shift) View.PickLink(r); break;
                    case CashSpot.Buy: View.PickBuy(r); break;
                    case CashSpot.ToBasket: View.PickToBasket(r); break;
                    case CashSpot.Tick: View.PickTick(r); break;
                    case CashSpot.Remove: View.PickRemove(r); break;
                }
                break;
        }
    }

    public override bool HasRightClick(PlaceHit hit) => (CashSpot)hit.Part == CashSpot.Slot;
    protected override void RightClick(PlaceHit hit, double x, double y) { if (HasRightClick(hit)) View.UseSlot(hit.Index, 1); }

    /// <summary>A product's small button and its light show while the mouse is on it.</summary>
    protected override PlacedMarks HoverMarks(PlaceHit from, PlaceHit to) => PlacedMarks.States;

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (CashSpot)hit.Part switch
    {
        CashSpot.Product => null,
        CashSpot.Buy => "$s_marketbill_btn_buy",
        CashSpot.ToBasket or CashSpot.Basket => "$s_cashshop_btn_basket",
        CashSpot.Home => "$s_cashshop_btn_home",
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => View.BasketShown ? ((int)CashSpot.All, 0) : ((int)CashSpot.Buy, 1);
    public override object PadPage => View.BasketShown ? basket : shelves;
    static readonly object basket = new(), shelves = new();
    /// <summary>The pad's button takes a thing out of the storage as a double click does.</summary>
    public void Use(int slot) => View.UseSlot(slot, 0);
    public override bool HasTabs => true;
    public override bool StepTab(int by) { View.PickTab(!View.BasketShown); return true; }
}
