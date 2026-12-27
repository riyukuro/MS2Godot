using Ms2.Ui.Hud;

namespace Ms2.Ui.Shop;

// the figure at the left with its controls, what a press does, and the pad
public sealed partial class MeratMarketWindow
{
    public const double FigureX = 13, FigureY = 64, FigureWidth = 450, FigureHigh = 730;
    /// <summary>The part of the figure's place that turns it.</summary>
    public const double TurnX = FigureX + 8, TurnY = FigureY, TurnWidth = 434, TurnHeight = 670;
    public const double PoseX = FigureX + 163, PoseY = FigureY + 596, PoseStep = 42, PoseWidth = 40, PoseHeight = 44;
    public const int Poses = 3;
    public const double SkinX = FigureX + 13, SkinY = FigureY + 606, SkinWidth = 38, SkinHeight = 36;
    /// <summary>The slider of the ground behind the figure: its groove goes upwards from its foot.</summary>
    public const double GroundX = FigureX + 15, GroundTop = FigureY + 167, GroundWidth = 18, GroundHigh = 144;
    public const double WornX = FigureX + 380, WornY = FigureY + 12, WornStep = 62, WornSize = 60;
    public const int WornInColumn = 9;
    public const double MusicX = FigureX + 148, MusicY = FigureY + 512, SeekX = MusicX + 8, SeekY = MusicY + 41, SeekWidth = 147, SeekHeight = 23;

    void LayFigure(PlaceList into)
    {
        var f = View.Figure;
        into.Begin();
        Put(into, MeratSpot.Turn, 0, TurnX, TurnY, TurnWidth, TurnHeight);
        Put(into, MeratSpot.Ground, 0, GroundX, GroundTop, GroundWidth, GroundHigh, pad: false);
        if (f.Radio) for (int i = 0; i < 2; i++) Put(into, MeratSpot.Model, i, FigureX + (i == 0 ? 4 : 91), FigureY + 652, i == 0 ? 86 : 150, 27);
        if (f.HasColoring) Put(into, MeratSpot.Coloring, 0, FigureX + 293, FigureY + 652, 153, 27);
        Put(into, MeratSpot.Bare, 0, FigureX + 4, FigureY + 685, 106, 42, off: !f.CanBare);
        Put(into, MeratSpot.OwnClothes, 0, FigureX + 110, FigureY + 685, 106, 42, off: !f.CanWearOwn);
        if (f.Blueprint.Length > 0) Put(into, MeratSpot.HouseShown, 0, FigureX + 290, FigureY + 685, 156, 42);
        else Put(into, MeratSpot.BuyWorn, 0, FigureX + 290, FigureY + 685, 156, 42);
        if (f.HasPoses) for (int i = 0; i < Poses; i++) Put(into, MeratSpot.Pose, i, PoseX + PoseStep * i, PoseY, PoseWidth, PoseHeight);
        if (f.HasSkins) for (int i = 0; i < f.Skins.Count; i++) Put(into, MeratSpot.Skin, i, SkinX + SkinWidth * (i % 3), SkinY + (SkinHeight + 2) * (i / 3 - (f.Skins.Count - 1) / 3), SkinWidth, SkinHeight);
        if (f.HasMusic)
        {
            Put(into, MeratSpot.Rewind, 0, MusicX, MusicY - 19, 43, 43);
            Put(into, MeratSpot.Play, 0, MusicX + 46, MusicY - 32, 69, 69);
            Put(into, MeratSpot.Seek, 0, SeekX, SeekY, SeekWidth, SeekHeight);
        }
        if (f.Worn.Count == 0) return;
        into.Begin();
        for (int i = 0; i < f.Worn.Count; i++)
        {
            var (x, y) = WornAt(i);
            Put(into, MeratSpot.Worn, i, x, y, WornSize, WornSize, Thing(f.Worn[i]));
            Put(into, MeratSpot.WornOff, i, x + 40, y - 2, 22, 23, Thing(f.Worn[i]));
        }
        static long Thing(MarketWorn w) => HashCode.Combine(w.Slot, w.Oid);
    }

    public static (double X, double Y) WornAt(int i) => (WornX - WornStep * (i / WornInColumn), WornY + WornStep * (i % WornInColumn));

    // ---- what a press does

    protected override void Click(PlaceHit hit, bool shift)
    {
        int i = hit.Index;
        var f = View.Figure;
        switch ((MeratSpot)hit.Part)
        {
            case MeratSpot.Tab: View.PickTab(i); break;
            case MeratSpot.StarShop: View.PickStarShop(); break;
            case MeratSpot.Shop: Open(Drop.Shop); break;
            case MeratSpot.Sort: Open(Drop.Sort); break;
            case MeratSpot.Job: Open(Drop.Job); break;
            case MeratSpot.ShopRow: Open(Drop.None); View.PickShop(i); break;
            case MeratSpot.SortRow: Open(Drop.None); View.PickSort(i); break;
            case MeratSpot.JobRow: Open(Drop.None); View.PickJob(i); break;
            case MeratSpot.Gender: View.PickGender(i); break;
            case MeratSpot.Magnifier: View.PickSearch(); break;
            case MeratSpot.BuyMerets: View.PickBuyMerets(); break;
            case MeratSpot.Category: if (View.Page is { } p && (uint)i < (uint)p.ShownCategories.Count) View.PickCategory(p.ShownCategories[i]); break;
            case MeratSpot.Seller: View.PickSeller(i); break;
            case MeratSpot.SellerOff: View.PickRemoveSeller(i); break;
            case MeratSpot.Refresh: View.PickRefresh(); break;
            case MeratSpot.First: View.PickFirstPage(); break;
            case MeratSpot.Before: View.PickPages(-1); break;
            case MeratSpot.Next: View.PickPages(1); break;
            case MeratSpot.Number: View.PickNumber(hit.Index); break;
            case MeratSpot.Offer: if (View.Tab != MeratMarketView.Own) View.PickOffer(RowOf(i)); break;
            case MeratSpot.Buy: case MeratSpot.Luck: View.PickBuy(RowOf(i)); break;
            case MeratSpot.Buy2: View.PickBuy(RowOf(i), true); break;
            case MeratSpot.ToBasket: View.PickToBasket(RowOf(i)); break;
            case MeratSpot.Estimate: View.PickEstimate(RowOf(i)); break;
            case MeratSpot.House: View.PickModelHouse(RowOf(i)); break;
            case MeratSpot.Recipe: View.PickRecipe(RowOf(i)); break;
            case MeratSpot.Inside: View.PickInside(RowOf(i)); break;
            case MeratSpot.Save: View.PickSave(RowOf(i)); break;
            case MeratSpot.Report: View.PickReport(RowOf(i)); break;
            case MeratSpot.Extra: View.PickExtra(RowOf(i)); break;
            case MeratSpot.Banner: View.PickBanner(i); break;
            case MeratSpot.TickAll: View.PickTickAll(); break;
            case MeratSpot.Tick: View.PickTick(RowOf(i)); break;
            case MeratSpot.Remove: View.PickRemoveLine(RowOf(i)); break;
            case MeratSpot.BuyTicked: View.PickBuyTicked(false); break;
            case MeratSpot.GiftTicked: View.PickBuyTicked(true); break;
            case MeratSpot.StopSale: View.PickStopSale(RowOf(i)); break;
            case MeratSpot.Resale: View.PickResale(RowOf(i)); break;
            case MeratSpot.Delete: View.PickDelete(RowOf(i)); break;
            case MeratSpot.NewDesign: View.PickNewDesign(); break;
            case MeratSpot.Collect: View.PickCollect(); break;
            case MeratSpot.History: View.PickHistory(); break;
            case MeratSpot.Model: View.PickModel(i); break;
            case MeratSpot.Coloring: View.PickColoring(); break;
            case MeratSpot.BuyWorn: View.PickBuyWorn(); break;
            case MeratSpot.OwnClothes: View.PickOwnClothes(); break;
            case MeratSpot.Bare: View.PickBare(); break;
            case MeratSpot.Skin: View.PickSkin(i); break;
            case MeratSpot.Pose: View.PickPose(i); break;
            case MeratSpot.Worn: if ((uint)i < (uint)f.Worn.Count) View.PickWorn(f.Worn[i]); break;
            case MeratSpot.WornOff: if ((uint)i < (uint)f.Worn.Count) View.PickTakeOff(f.Worn[i]); break;
            case MeratSpot.Play: View.PickPlay(); break;
            case MeratSpot.Rewind: View.PickRewind(); break;
            case MeratSpot.HouseShown: View.PickModelHouseShown(); break;
        }
    }

    void Open(Drop what)
    {
        Dropped = Dropped == what ? Drop.None : what;
        Relay();
    }

    public override bool HasRightClick(PlaceHit hit) => hit.Part == (int)MeratSpot.Seller;
    protected override void RightClick(PlaceHit hit, double x, double y) => View.PickSellerMenu(hit.Index, x, y);

    protected override bool CloseOver()
    {
        if (Dropped == Drop.None) return false;
        Open(Drop.None);
        return true;
    }

    // ---- the figure and the sliders

    protected override int FigurePart => (int)MeratSpot.Turn;
    protected override void FigureHeld(int button) => View.FigureDown(button);
    protected override void FigureDragged(int button, double fromX, double fromY) => View.FigureMove(button, fromX, fromY);
    protected override void FigureFreed() => View.FigureUp();
    protected override void FigureWheeled(int steps) => View.FigureWheel(steps);

    protected override void Taken(PlaceHit part) => Slide(part);
    protected override void Dragged(PlaceHit part, double byX, double byY) => Slide(part);
    void Slide(PlaceHit part)
    {
        var (x, y) = Mouse;
        if (part.Part == (int)MeratSpot.Ground) View.SetGround(1 - (y - GroundTop) / GroundHigh);
        else if (part.Part == (int)MeratSpot.Seek) View.SeekMusic((int)Math.Round((x - SeekX) / SeekWidth * View.Figure.Seconds));
    }

    protected override int FieldPart => (int)MeratSpot.Search;
    protected override double FieldX => SearchX + TextX + 2;
    protected override void Typed() => Relay(PlacedMarks.Search | PlacedMarks.States);

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (MeratSpot)hit.Part switch
    {
        MeratSpot.Buy or MeratSpot.Buy2 or MeratSpot.BuyTicked => "$s_marketbill_btn_buy",
        MeratSpot.GiftTicked => "$s_marketbill_btn_gift",
        MeratSpot.BuyMerets => "$s_meratmarket_btn_buy_merat",
        MeratSpot.Turn or MeratSpot.Ground or MeratSpot.Seek => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => View.Page is { ShownCount: > 0 } ? ((int)MeratSpot.Offer, Offers.First * ColumnsOf(View.Page)) : ((int)MeratSpot.Tab, View.Tab);
    object page = new();
    public override object PadPage => page;
    public override bool HasTabs => true;
    public override bool StepTab(int by)
    {
        var tabs = View.TabList.Where(static t => t.Visible).ToList();
        int at = tabs.FindIndex(t => t.Index == View.Tab), n = tabs.Count;
        if (n == 0) return false;
        View.PickTab(tabs[at < 0 ? 0 : (at + by + n) % n].Index);
        return true;
    }
    public override bool HasCategories => !Categories.Hidden && Categories.Count > 0;
    public override bool StepCategory(int by)
    {
        if (View.Page is not { } p || Categories.Hidden) return false;
        if (p.Kind == MarketPageKind.Saved) { View.PickSeller(Math.Clamp(p.Seller + by, 0, p.Sellers.Count - 1)); Categories.Show(p.Seller, SellerHeight); return true; }
        int at = -1;
        for (int i = 0; i < p.ShownCategories.Count; i++) if (p.ShownCategories[i] == p.Category) at = i;
        if (at + by < 0 || at + by >= p.ShownCategories.Count) return false;
        View.PickCategory(p.ShownCategories[at + by]);
        for (int i = 0; i < p.ShownCategories.Count; i++) if (p.ShownCategories[i] == p.Category) Categories.Show(i, CategoryHeight);
        return true;
    }
}
