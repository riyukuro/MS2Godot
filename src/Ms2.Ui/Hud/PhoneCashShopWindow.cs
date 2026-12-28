using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// The Korean cash shop laid out for fingers: its shelves, the basket and the storage as pages of large rows, and beside them what is chosen
/// with its buttons. A tap on a product chooses it; only the button with its price opens the bill. What the page shows and what a tap
/// reports are <see cref="CashShopView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneCashShopWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2826;
    const double TabWidth = 280, SideWidth = 1000, RowHigh = 210;
    const string Coin = "component_v1#export_common_icon_cash", Take = "$s_ms2godot_pad_take", Link = "$s_ms2godot_bag_link", Choose = "$s_ms2godot_bag_choose";
    /// <summary>The pictures the window needs, loaded before it opens.</summary>
    public static readonly string[] Pictures = [Coin, PageBack, PageOn, .. new[] { ShopController.CurrencyIcon(0, 0, true).Icon }.Where(static n => n.Length > 0)];
    static readonly string[] tags = ["", "new", "hot", "event", "sale", "special"];

    enum Leaf { Home, Basket, Storage }

    readonly PhoneArea tabs, goods, side;
    Leaf at;
    CashRow chosen;
    int held = -1;
    public CashShopView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Tabs => tabs;
    public PhoneArea Goods => goods;
    public PhoneArea Side => side;
    /// <summary>The tooltip of a product, null for none.</summary>
    public Func<CashRow, IDictionary<string, object>> TipOf = static _ => null;

    public PhoneCashShopWindow(PhoneKit kit) : base(kit)
    {
        int g = M.Gap, tab = Math.Max(M.S(TabWidth), M.Button), wide = M.S(SideWidth);
        tabs = AddArea("tabs", Inside.Right - tab, tab, true);
        side = AddArea("side", tabs.Box.X - g - wide, wide, true);
        goods = AddArea("goods", Inside.X, side.Box.X - g - Inside.X, true);
        View.Moved = Changes;
        Take(View);
        CloseEdges = CloseEdges with { X = tabs.Box.X, W = tab };
        MoneyEdges = new PhoneRect(side.Box.X, 0, side.Box.W, M.Button);
    }

    public override void Start()
    {
        SetTitle(T("$s_cashshop_title"), Coin);
        ShowMoney();
        MarkAll();
    }

    void ShowMoney() => SetMoney([new("cash", Coin, Number(View.Cash), View.CanCharge ? View.PickCharge : null)]);

    void Changes(CashChange what)
    {
        if ((what & CashChange.Tab) != 0)
        {
            Go(View.BasketShown ? Leaf.Basket : at == Leaf.Storage ? at : Leaf.Home);
            return;
        }
        if ((what & CashChange.Cash) != 0) ShowMoney();
        if ((what & (CashChange.Products | CashChange.Basket)) != 0)
        {
            // what was chosen can be gone, or have another price by now
            if (chosen != null) chosen = Rows().FirstOrDefault(r => r.Id == chosen.Id);
            Mark(goods); Mark(side);
        }
        if ((what & CashChange.Storage) != 0) { if (View.Held(held) == null) held = -1; if (at == Leaf.Storage) { Mark(goods); Mark(side); } }
        if ((what & CashChange.Banners) != 0) Mark(goods);
    }

    IEnumerable<CashRow> Rows()
    {
        if (at == Leaf.Basket) return View.Basket;
        return at == Leaf.Storage ? [] : Enumerable.Range(0, CashShopView.Columns * CashShopView.Shelves).Select(View.At).Where(static r => r != null);
    }

    void Go(Leaf to)
    {
        if (PopupName != null) ClosePopup();
        (at, chosen, held) = (to, null, -1);
        goods.List.Scroll.Jump(0);
        side.List.Scroll.Jump(0);
        MarkAll();
    }

    /// <summary>The storage is a page of its own here; the mouse's window has it beside the others.</summary>
    void Open(Leaf to)
    {
        if (to == at) return;
        if (to != Leaf.Storage && View.BasketShown != (to == Leaf.Basket)) { at = to; View.PickTab(to == Leaf.Basket); }
        else Go(to);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == tabs)
            Kit.Column(tabs, "tabs", tabs.Box.Less(M.CellGap), Math.Max(M.S(130), M.Button) + M.RowGap,
            [
                new("tab home", PhoneMarkup.Text(T("$s_cashshop_btn_home")), () => Open(Leaf.Home)),
                new("tab basket", PhoneMarkup.Text(T("$s_cashshop_btn_basket")), () => Open(Leaf.Basket)),
                new("tab storage", PhoneMarkup.Text(T("$s_cashshop_inven_name")), () => Open(Leaf.Storage)),
            ], (int)at);
        else if (area == goods) { if (at == Leaf.Storage) BuildStorage(); else BuildGoods(); }
        else if (area == side) BuildSide();
    }

    // ---- the products

    void BuildGoods()
    {
        var c = ContentOf(goods);
        var l = goods.List;
        int g = M.Gap;
        bool basket = at == Leaf.Basket;
        if (basket)
        {
            string none = View.Ticked > 0 ? null : PhoneMarkup.Text(T("$s_cashshop_basket_select_all"));
            Kit.ButtonRow(goods.Parts, "foot", FootOf(goods),
            [
                new("tick all", (View.AllTicked ? "\u2713 " : "") + PhoneMarkup.Text(T("$s_cashshop_basket_select_all")), View.PickAll, View.Basket.Count > 0 ? null : PhoneMarkup.Text(T("$s_cashshop_btn_basket")), Look: View.AllTicked ? PhoneLook.CellOn : PhoneLook.Grey),
                new("buy ticked", PhoneMarkup.Text(T("$s_cashshop_basket_buy")), View.PickBuyTicked, none, Look: PhoneLook.Yellow, Key: string.Join(' ', View.Basket.Where(View.IsTicked).Select(KeyOf))),
            ], M.Small);
        }
        var view = basket ? c with { H = FootTop - g - c.Y } : c;
        var rows = Rows().ToList();
        var banners = basket ? [] : new[] { 0, 1 }.Where(i => View.Banner(i).Length > 0).ToArray();
        int columns = basket ? 1 : 2, wide = (view.W + g) / columns - g, head = banners.Length > 0 ? 1 : 0;
        if (rows.Count + head == 0) { Empty(view); return; }
        int high = Rows(l, view, Math.Max(M.S(RowHigh), M.Tap + 2 * g), (rows.Count + columns - 1) / columns + head);
        for (int i = 0; i < banners.Length; i++)
        {
            int n = banners[i];
            var box = new PhoneRect(i * (wide + g), 0, wide, high);
            var p = Card("banner " + Id(n), box, () => View.PickBanner(n));
            double part = Math.Min((double)(wide - g) / CashShopWindow.BannerWidth, (double)(high - g) / CashShopWindow.BannerHeight);
            int w = (int)(CashShopWindow.BannerWidth * part), h = (int)(CashShopWindow.BannerHeight * part);
            p.Icons.Add(new PhoneIcon(View.Banner(n), new PhoneRect(box.X + (wide - w) / 2, (high - h) / 2, w, h)));
            l.Parts.Add(p);
        }
        for (int i = 0; i < rows.Count; i++) AddRow(rows[i], new PhoneRect(i % columns * (wide + g), (i / columns + head) * l.Row, wide, high), basket);
        Barred(goods);
    }

    void Empty(PhoneRect view)
    {
        goods.List.Clear();
        (goods.List.Bar, goods.List.View, goods.List.Content) = (default, default, 0);
        goods.Parts.Add(Kit.Text("empty", PhoneMarkup.Text(T("$s_ms2godot_shop_empty")), M.S(44), PhoneKit.Quiet, view.X + view.W / 2, view.Y + view.H / 2, PhoneAlign.Middle, view.W - 4 * M.Gap));
    }

    static string KeyOf(CashRow r) => r.Number + ":" + r.Price;

    void Pick(CashRow r)
    {
        chosen = r;
        side.List.Scroll.Jump(0);
        Mark(goods); Mark(side);
    }

    void AddRow(CashRow r, PhoneRect box, bool basket)
    {
        var parts = goods.List.Parts;
        int g = M.Gap, slot = box.H - 2 * g, x = box.X + g, right = box.Right - M.TextMargin;
        bool on = chosen?.Id == r.Id;
        var card = Card("product " + r.Number, box, () => Pick(r), on ? PhoneLook.CardOn : PhoneLook.Card);
        (card.Chosen, card.Key) = (on, r.Number);
        parts.Add(card);
        if (basket)
        {
            int tick = Math.Max(M.S(150), M.Tap), remove = Math.Max(M.S(150), M.Tap), y = box.Y + (box.H - tick) / 2;
            bool ticked = View.IsTicked(r);
            var check = Kit.Button("tick " + r.Number, new PhoneRect(x, y, tick, tick), ticked ? "\u2713" : " ", () => View.PickTick(r), ticked ? PhoneLook.CellOn : PhoneLook.Grey, size: M.S(64));
            (check.Chosen, check.Key) = (ticked, r.Number);
            parts.Add(check);
            var off = Kit.Button("remove " + r.Number, new PhoneRect(box.Right - g - remove, y, remove, tick), "\u00d7", () => View.PickRemove(r), size: M.S(64));
            off.Key = r.Number;
            parts.Add(off);
            x += tick + g;
            right = off.Box.X - 2 * g;
        }
        var picture = Kit.SlotAt("picture " + r.Number, 0, new PhoneRect(x, box.Y + g, slot, slot), null);
        if (r.Icon.Length > 0) picture.Icons.Add(new PhoneIcon(r.Icon, picture.Box.Less(M.S(12))));
        parts.Add(picture);
        x += slot + g;
        int room = right - x, upper = box.Y + box.H / 3, lower = box.Y + box.H * 2 / 3;
        Kit.Put(card, PhoneMarkup.Text(r.Name), M.S(42), r.Gone ? PhoneKit.OffInk : PhoneKit.White, x, upper, room, cut: true);
        if (r.Gone) { Kit.Put(card, PhoneMarkup.Text(T("$s_meratmarket_btn_soldout_premium")), M.S(36), PhoneKit.Bad, x, lower, room); return; }
        double tag = Kit.Put(card, Tag(r), M.S(34), PhoneKit.Yellow, x, lower, room * 0.35);
        int from = PhonePrice.Put(Kit, card, r.Price, M.S(44), PhoneKit.White, right, lower, room - tag - g);
        if (r.Before.Length > 0 && from - 2 * g - x - tag > M.S(90)) PhonePrice.Put(Kit, card, r.Before, M.S(34), PhoneKit.Quiet, from - 2 * g, lower, from - 3 * g - x - tag, struck: true);
    }

    string Tag(CashRow r) => r.SaleTag > 0 && r.SaleTag < tags.Length ? PhoneMarkup.Text(T("$s_saletag_" + tags[r.SaleTag])) : "";

    // ---- the storage

    void BuildStorage()
    {
        var c = ContentOf(goods);
        int g = M.Gap, cell = Math.Max(M.S(190), M.Tap), columns = Math.Max(1, (c.W + g) / (cell + g));
        cell = (c.W + g) / columns - g;
        BuildTurn(goods, FootOf(goods), View.Page, View.HasBefore, View.HasNext, on => { if (on) View.PickNext(); else View.PickBefore(); }, T("$s_ms2godot_mail_first_page"), T("$s_ms2godot_mail_last_page"));
        var foot = FootOf(goods);
        var (info, size) = Kit.Fit(PhoneMarkup.Text(T("$s_cashshop_inven_info")).Replace('\n', ' '), M.S(38), c.W - TurnWidth - 3 * g, foot.H, 3);
        int pitch = PhoneKit.LinePitch(size), first = foot.Y + (foot.H - (info.Length - 1) * pitch) / 2;
        for (int i = 0; i < info.Length; i++) goods.Parts.Add(Kit.Text("info " + Id(i), info[i], size, PhoneKit.Quiet, c.X + g, first + i * pitch));
        var view = c with { H = FootTop - g - c.Y };
        if (View.Storage.Count == 0) { Empty(view); return; }
        Kit.Slots(goods.List, view, columns, cell, View.Storage.Count, i => "slot " + Id(i), Hold);
        for (int i = 0; i < goods.List.Parts.Count; i++)
        {
            var p = goods.List.Parts[i];
            if (View.Held(i) is not { Item: not null } item) { p.Tap = null; continue; }
            p.Shows = item;
            p.Chosen = held == i;
        }
        Barred(goods);
    }

    void Hold(int slot)
    {
        held = slot;
        side.List.Scroll.Jump(0);
        Mark(goods); Mark(side);
    }

    // ---- what is chosen

    void BuildSide()
    {
        Sheet.Clear();
        var item = at == Leaf.Storage ? View.Held(held) : null;
        if (item == null && chosen == null) { (Sheet.Nothing, Sheet.Empty) = (true, T(Choose)); BuildSheet(side, Sheet); return; }
        if ((item != null ? View.TipOf(item) : TipOf(chosen)) is IReadOnlyDictionary<string, object> tip && tip.ContainsKey("itemName")) ItemSheet.Fill(Sheet, tip, "", "");
        Sheet.Slot = 0;
        if (item != null)
        {
            int slot = held;
            Sheet.Main = new("take", T(Take), () => View.UseSlot(slot, 0), Look: PhoneLook.Yellow, Key: Id(item.Item?.Data.Id ?? 0));
        }
        else
        {
            var r = chosen;
            if (Sheet.Name.Length == 0) Sheet.Name = PhoneMarkup.Text(r.Name);
            var (coin, text) = PhonePrice.Of(r.Price, Kit);
            Sheet.Main = new("buy", PhoneMarkup.Text(T("$s_marketbill_btn_buy")) + "  " + text, () => View.PickBuy(r), r.Gone ? PhoneMarkup.Text(T("$s_meratmarket_btn_soldout_premium")) : null, coin, PhoneLook.Yellow, Key: KeyOf(r));
            if (at == Leaf.Home) Sheet.Row.Add(new("to basket", PhoneMarkup.Text(T("$s_cashshop_btn_basket")), () => View.PickToBasket(r), Key: r.Number));
            Sheet.Row.Add(new("link", T(Link), () => View.PickLink(r), Key: r.Number));
        }
        BuildSheet(side, Sheet);
        foreach (var p in side.Parts)
        {
            if (p.Kind == PhoneKind.Slot && item != null) p.Shows = item;
            else if (p.Kind == PhoneKind.Slot && chosen.Icon.Length > 0) p.Icons.Add(new PhoneIcon(chosen.Icon, p.Box.Less(M.S(12))));
        }
    }
}
