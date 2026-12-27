using Ms2.Quest;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Shop;

// the offers of a page as rows, and the row of buttons below them
public sealed partial class PhoneMeratMarketWindow
{
    static readonly string[] tags = ["", "new", "hot", "event", "sale", "special"];

    void BuildGoods()
    {
        goods.List.Clear();
        goods.List.Bar = default;
        if (View.Page is not { } p) return;
        var c = ContentOf(goods);
        int g = M.Gap;
        BuildFoot(p);
        var room = HasFoot(p) ? c : c with { H = FootOf(goods).Bottom - c.Y };
        int count = p.ShownCount + p.Second.Count;
        if (count == 0)
        {
            // before a seller is chosen nothing is on its way
            if (p.Kind == MarketPageKind.Saved && p.Seller < 0 && p.Sellers.Count > 0) return;
            Empty(room, !p.Filled ? T(WaitLabel) : p.Empty.Length > 0 ? T(p.Empty) : T(p.Kind == MarketPageKind.Search ? "$s_meratmarket_text_empty_search" : "$s_meratmarket_text_empty_sales"));
            return;
        }
        bool wide = p.Kind is MarketPageKind.Cards or MarketPageKind.Sets, one = wide || p.Kind is MarketPageKind.Basket or MarketPageKind.MyShop || room.W < 2 * M.S(760) + g;
        int columns = one ? 1 : 2, width = (room.W + g) / columns - g, rows = (count + columns - 1) / columns;
        int high = Rows(goods.List, room, Math.Max(M.S(wide ? 330 : RowHigh), M.Tap + 2 * g), rows);
        for (int i = 0; i < count; i++)
        {
            if ((i < p.ShownCount ? p.At(i) : p.Second[i - p.ShownCount]) is not { } r) continue;
            var box = new PhoneRect(i % columns * (width + g), i / columns * goods.List.Row, width, high);
            if (wide) AddBoard(r, box);
            else if (p.Kind == MarketPageKind.Basket) AddLine(r, box);
            else if (p.Kind == MarketPageKind.MyShop) AddOwn(r, box);
            else AddTile(r, box);
        }
        Barred(goods);
    }

    void Empty(PhoneRect room, string say)
    {
        goods.List.View = default;
        goods.List.Content = 0;
        goods.List.Sized();
        int size = M.S(44), pitch = PhoneKit.LinePitch(size);
        var lines = Kit.Wrap([new PhoneRun(PhoneMarkup.Text(say), PhoneKit.Quiet)], size, room.W - 4 * M.Gap);
        int first = room.Y + room.H / 2 - (lines.Count - 1) * pitch / 2;
        for (int i = 0; i < lines.Count; i++)
            goods.Parts.Add(Kit.Text("empty " + Id(i), string.Concat(lines[i].Select(static r => r.Text)), size, PhoneKit.Quiet, room.X + room.W / 2, first + i * pitch, PhoneAlign.Middle, room.W - 4 * M.Gap));
    }

    // ---- a row

    /// <summary>A row's name in the list: an offer can stand in the basket more than once.</summary>
    string RowName(MarketRow r) => View.Tab == MeratMarketView.Basket ? r.Oid + " " + Id(r.Index) : r.Oid;

    PhonePart Row(MarketRow r, PhoneRect box, Action tap)
    {
        var card = Card("offer " + RowName(r), box, tap);
        card.Key = r.Oid;
        goods.List.Parts.Add(card);
        return card;
    }

    /// <summary>A price with the coin the client gave it, ending at <paramref name="right"/>; returns where it begins.</summary>
    int PutPrice(PhonePart into, string html, int size, uint color, int right, int middle, double room, bool struck = false) => PhonePrice.Put(Kit, into, html, size, color, right, middle, room, struck);

    /// <summary>The price before a sale struck through, and the one asked; both in the second money when there is one.</summary>
    void PutPrices(PhonePart p, MarketRow r, int right, int middle, int x)
    {
        int g = M.Gap;
        uint color = View.CanBuy(r) || r.State != 0 ? PhoneKit.White : PhoneKit.OffInk;
        int at = PutPrice(p, r.SalePrice, M.S(44), color, right, middle, right - x);
        if (r.Price.Length > 0 && at - 2 * g - x > M.S(90)) at = PutPrice(p, r.Price, M.S(34), PhoneKit.Quiet, at - 2 * g, middle, at - 2 * g - x, struck: true);
        if (r.TwoPrices && at - 2 * g - x > M.S(90)) PutPrice(p, r.SalePrice2, M.S(44), color, at - 2 * g, middle, at - 2 * g - x);
    }

    /// <summary>The picture of an offer with its count, and where the texts beside it begin.</summary>
    int PutPicture(MarketRow r, PhonePart card, int from)
    {
        int g = M.Gap, slot = card.Box.H - 2 * g;
        var box = new PhoneRect(from + g, card.Box.Y + g, slot, slot);
        var p = Kit.SlotAt("picture " + RowName(r), 0, box, null);
        if (r.Icon.Length > 0 && !r.Blind) p.Icons.Add(new PhoneIcon(r.Icon, box.Less(M.S(12))));
        if (r.Count > 1) p.Texts.Add(new PhoneText(Number(r.Count), M.S(34), PhoneKit.White, box.Right - M.S(12), box.Bottom - M.S(26), PhoneAlign.Right, 2));
        goods.List.Parts.Add(p);
        return box.Right + g;
    }

    /// <summary>Why it cannot be had, else what is special about it.</summary>
    (string Text, uint Color) Note(MarketRow r) =>
        r.Expired ? (T("$s_meratmarket_text_limited_expired"), PhoneKit.Bad)
        : r.Gone ? (T(r.LimitReached || r.Premium ? "$s_meratmarket_btn_soldout_premium" : "$s_meratmarket_btn_soldout"), PhoneKit.Bad)
        : r.Locked && r.Needs.Length > 0 ? (r.Needs, PhoneKit.Bad)
        : CountOf(r) is { Length: > 0 } count ? (count, PhoneKit.Yellow)
        : r.Luck.Length > 0 ? (r.Luck, PhoneKit.Yellow)
        : r.Remain.Length > 0 ? (r.Remain, PhoneKit.Quiet)
        : r.StarPoint.Length > 0 ? (r.StarPoint, PhoneKit.Quiet)
        : r.Premium || r.Seller.Length == 0 ? ("", PhoneKit.Quiet) : (r.Seller, PhoneKit.Quiet);

    string Tag(MarketRow r) => r.SaleTagText.Length > 0 ? PhoneMarkup.Text(r.SaleTagText) : r.SaleTag > 0 && r.SaleTag < tags.Length ? PhoneMarkup.Text(T("$s_saletag_" + tags[r.SaleTag])) : "";

    string CountOf(MarketRow r)
    {
        if (r.Clock == MarketClock.None) return "";
        string time = CharacterListController.TimeSpanText((uint)View.Left(r), true);
        return r.Clock switch
        {
            MarketClock.Soon => T("$s_meratmarket_text_changeable_comming_soon"),
            MarketClock.Next => ClientFormat.Format(T("$s_meratmarket_text_changeable_nextTime"), time),
            _ => ClientFormat.Format(T("$s_meratmarket_text_changeable_remainTime"), time),
        };
    }

    /// <summary>The first line of an offer's name: in the own shop it is what the player gave it, and no markup is read in it.</summary>
    double PutName(PhonePart p, MarketRow r, int x, int middle, double room)
    {
        string name = View.Tab == MeratMarketView.Own ? r.Name : PhoneMarkup.Text(r.Name);
        return Kit.Put(p, name, M.S(42), r.Gone ? PhoneKit.OffInk : PhoneKit.White, x, middle, room, cut: true);
    }

    void AddTile(MarketRow r, PhoneRect box)
    {
        var card = Row(r, box, r.Blind ? null : () => Choose(r));
        int g = M.Gap, x = PutPicture(r, card, box.X), right = box.Right - M.TextMargin, room = right - x, third = (box.H - 2 * g) / 3;
        int Middle(int k) => box.Y + g + third * k + third / 2;
        if (r.Blind) { Kit.Put(card, PhoneMarkup.Text(T("$s_meratmarket_text_ban_msg")), M.S(40), PhoneKit.Bad, x, box.Y + box.H / 2, room); return; }
        double tag = Kit.Put(card, Tag(r), M.S(34), PhoneKit.Yellow, right, Middle(0), room * 0.35, align: PhoneAlign.Right);
        PutName(card, r, x, Middle(0), room - (tag > 0 ? tag + g : 0));
        var (note, color) = Note(r);
        Kit.Put(card, PhoneMarkup.Text(note), M.S(34), color, x, Middle(1), room, cut: true);
        if (!r.Gone) PutPrices(card, r, right, Middle(2), x);
    }

    /// <summary>An offer of the home or a set: its picture is a wide one with the texts beside it.</summary>
    void AddBoard(MarketRow r, PhoneRect box)
    {
        var card = Row(r, box, () => Choose(r));
        int g = M.Gap, high = box.H - 2 * g, wide = (int)Math.Round(high * MeratMarketWindow.CardWidth / MeratMarketWindow.CardHeight);
        var board = new PhonePart { Name = "board " + r.Oid, Kind = PhoneKind.Picture, Look = PhoneLook.Field, Box = new PhoneRect(box.X + g, box.Y + g, wide, high) };
        if (r.Ground.Length > 0) board.Icons.Add(new PhoneIcon(r.Banner ? r.Ground : Boards + r.Ground, board.Box));
        else if (r.Icon.Length > 0) board.Icons.Add(new PhoneIcon(r.Icon, new PhoneRect(board.Box.X + (wide - high) / 2, board.Box.Y, high, high)));
        goods.List.Parts.Add(board);
        string name = r.Name.Length > 0 ? PhoneMarkup.Text(r.Name) : TipName(r);
        int x = board.Box.Right + 2 * g, right = box.Right - M.TextMargin, room = right - x, line = M.S(52), y = box.Y + g;
        double tag = Kit.Put(card, Tag(r), M.S(36), PhoneKit.Yellow, right, y + line / 2, room * 0.3, align: PhoneAlign.Right);
        if (name.Length > 0)
        {
            Kit.Put(card, name, M.S(42), r.Gone ? PhoneKit.OffInk : PhoneKit.White, x, y + line / 2, room - (tag > 0 ? tag + g : 0), cut: true);
            y += line;
        }
        int rows = (box.Bottom - g - M.S(64) - line - y) / line, n = 0;
        foreach (var given in PhoneMarkup.Paragraphs(r.Desc, PhoneKit.OnCell))
            foreach (var runs in Kit.Wrap(given, M.S(38), room - (n == 0 && name.Length == 0 && tag > 0 ? tag + g : 0)))
                if (n < rows)
                {
                    var part = Kit.Line("desc", runs, M.S(38), x, y + n++ * line, line);
                    card.Texts.AddRange(part.Texts);
                    card.Icons.AddRange(part.Icons);
                }
        var (note, color) = Note(r);
        if (r.DrawnUntil.Length > 0) note += "  " + r.DrawnUntil;
        Kit.Put(card, PhoneMarkup.Text(note), M.S(36), color, x, box.Bottom - g - M.S(64) - line / 2, room, cut: true);
        if (View.MustDraw(r)) Kit.Put(card, PhoneMarkup.Text(T(DrawLabel(r))), M.S(40), PhoneKit.Yellow, right, box.Bottom - g - M.S(32), room, align: PhoneAlign.Right);
        else if (!r.Gone) PutPrices(card, r, right, box.Bottom - g - M.S(32), x);
    }

    static string DrawLabel(MarketRow r) => r.Kind == 2 ? "$s_meratmarket_text_random_payback_check" : "$s_meratmarket_text_random_sale_check";

    /// <summary>The offers of the home bring no name: it stands in their picture, or nowhere when that is a plain ground. A row tells the name of the thing.</summary>
    string TipName(MarketRow r)
    {
        return TipOf(r) is { } tip && tip.TryGetValue("itemName", out object name) ? PhoneMarkup.Text(ItemTooltipLayout.Text(name)) : "";
    }

    /// <summary>The tooltip of an offer's own thing, also when it is compared with a worn one.</summary>
    IReadOnlyDictionary<string, object> TipOf(MarketRow r)
    {
        if (View.OfferTip(r) is not IReadOnlyDictionary<string, object> tip) return null;
        return ItemTooltipLayout.Text(tip.TryGetValue("tooltip", out object how) ? how : null) == "export_common_tooltip_tooltipCompare" ? ItemTooltipLayout.Map(tip, "rhsTooltip") : tip;
    }

    void AddLine(MarketRow r, PhoneRect box)
    {
        int g = M.Gap, side = Math.Max(M.S(150), M.Tap), y = box.Y + (box.H - side) / 2;
        var card = Row(r, box, () => Choose(r));
        goods.List.Parts.Add(Check("tick " + RowName(r), new PhoneRect(box.X + g, y, side, side), null, r.Picked, () => View.PickTick(r)));
        int x = PutPicture(r, card, box.X + side + g), remove = Math.Max(M.S(230), M.Tap), right = box.Right - remove - 2 * g, room = right - x;
        PutName(card, r, x, box.Y + box.H / 3, room);
        double option = Kit.Put(card, PhoneMarkup.Text(r.Option), M.S(34), PhoneKit.Quiet, x, box.Y + box.H * 2 / 3, room * 0.5, cut: true);
        if (r.Gone) Kit.Put(card, PhoneMarkup.Text(Note(r).Text), M.S(34), PhoneKit.Bad, right, box.Y + box.H * 2 / 3, room - option - g, align: PhoneAlign.Right);
        else PutPrices(card, r, right, box.Y + box.H * 2 / 3, (int)(x + option + g));
        goods.List.Parts.Add(Kit.Button("remove " + RowName(r), new PhoneRect(box.Right - remove - g, y, remove, side), Head("basket_btn_remove_item"), () => View.PickRemoveLine(r), size: M.S(36)));
    }

    void AddOwn(MarketRow r, PhoneRect box)
    {
        var card = Row(r, box, () => Choose(r));
        int g = M.Gap, high = Math.Max(M.S(144), M.Tap), wide = M.S(330), y = box.Y + (box.H - high) / 2, right = box.Right - g;
        Act("delete", PhoneMarkup.Lines(T("$s_meratmarketreg_tooltip_btn_delete")).Split('\n')[0], () => View.PickDelete(r));
        if (r.State == MarketRow.OnSale) Act("stop", Btn("stopsale"), () => View.PickStopSale(r));
        else if (r.State == MarketRow.Stopped) Act("resale", Btn("resale"), () => View.PickResale(r));
        int x = PutPicture(r, card, box.X), third = (box.H - 2 * g) / 3, room = right - g - x;
        int Middle(int k) => box.Y + g + third * k + third / 2;
        double state = Kit.Put(card, PhoneMarkup.Text(T(r.StateText)), M.S(36), r.State == MarketRow.OnSale ? Good : r.State == MarketRow.Stopped ? PhoneKit.Bad : PhoneKit.Quiet, right - g, Middle(0), room * 0.4, align: PhoneAlign.Right);
        PutName(card, r, x, Middle(0), room - state - g);
        Kit.Put(card, PhoneMarkup.Text(r.Period), M.S(34), PhoneKit.Quiet, x, Middle(1), room, cut: true);
        double sold = Kit.Put(card, PhoneMarkup.Text(r.Sold), M.S(34), PhoneKit.Quiet, x, Middle(2), room * 0.5);
        PutPrices(card, r, right - g, Middle(2), (int)(x + sold + g));

        void Act(string name, string label, Action tap)
        {
            goods.List.Parts.Add(Kit.Button(name + " " + r.Oid, new PhoneRect(right - wide, y, wide, high), label, tap, size: M.S(38)));
            right -= wide + g;
        }
    }

    /// <summary>A box that is ticked or not, with its words beside the tick.</summary>
    PhonePart Check(string name, PhoneRect box, string label, bool on, Action tap)
    {
        var p = Kit.Button(name, box, on ? "\u2713" + (label != null ? "  " + label : "") : label ?? " ", tap, on ? PhoneLook.CellOn : PhoneLook.Grey, size: label == null ? M.S(64) : M.S(40));
        p.Chosen = on;
        return p;
    }

    // ---- the own shop's earnings

    void BuildEarned(MarketPage p, PhoneRect c)
    {
        int g = M.Gap, line = M.S(66), y = c.Y + g, x = c.X + g, room = c.W - 2 * g;
        var card = new PhonePart { Name = "earned", Kind = PhoneKind.Panel, Look = PhoneLook.CardHead, Box = new PhoneRect(c.X, c.Y, c.W, 3 * line + 2 * g) };
        left.Parts.Add(card);
        Put(T("$s_meratmarket_text_enable_calculate_price"), 38, PhoneKit.White);
        Put(p.Earned, 48, PhoneKit.Gold);
        Put(p.Counter, 36, PhoneKit.Quiet);
        string label = p.CollectText.Length > 0 ? PhoneMarkup.Text(T(p.CollectText)) : p.Collecting == 1 ? Btn("calculating") : Btn("calculate");
        left.Parts.Add(Kit.Button("collect", new PhoneRect(c.X, card.Box.Bottom + g, c.W, M.Button), label, View.PickCollect, PhoneLook.Yellow, p.CanCollect && p.Collecting != 1 ? null : p.Collecting == 1 ? T(WaitLabel) : T("$s_meratmarket_text_empty_sales"), M.S(42)));

        void Put(string text, int size, uint color)
        {
            Kit.Put(card, PhoneMarkup.Text(text), M.S(size), color, x, y + line / 2, room, cut: true);
            y += line;
        }
    }

    // ---- the buttons of a page

    static bool Turns(MarketPage p) => p.Kind is MarketPageKind.Shop or MarketPageKind.Cards or MarketPageKind.Sets or MarketPageKind.Saved or MarketPageKind.Search;
    /// <summary>The own shop has all its buttons beside its offers.</summary>
    static bool HasFoot(MarketPage p) => p.Kind != MarketPageKind.MyShop;

    /// <summary>What a page offers besides turning it and paying for what is ticked.</summary>
    List<PhoneKit.Cell> Actions(MarketPage p)
    {
        var cells = new List<PhoneKit.Cell>();
        if (p.Kind == MarketPageKind.Search && View.Shops.Count > 0)
            cells.Add(Choice("shop", View.Shops, View.ShopAt, at => { View.PickShop(at); View.PickSearch(); }));
        if (!p.Best && p.Kind is MarketPageKind.Shop or MarketPageKind.Saved or MarketPageKind.Search)
        {
            if (p.Sorts.Count > 0) cells.Add(Choice("sort", p.Sorts, p.Sort, View.PickSort));
            if (p.HasJob && p.Jobs.Count > 0) cells.Add(Choice("job", p.Jobs, p.Job, View.PickJob));
            if (p.HasGender) cells.Add(Choice("gender", Genders, p.Gender, View.PickGender));
        }
        switch (p.Kind)
        {
            case MarketPageKind.Shop: cells.Add(new("refresh", Head("btn_refresh"), View.PickRefresh)); break;
            case MarketPageKind.MyShop:
                cells.Add(new("new design", Btn("addnewitem"), View.PickNewDesign));
                cells.Add(new("history", Head("myshop_btn_history"), View.PickHistory));
                break;
            case MarketPageKind.Saved when (uint)p.Seller < (uint)p.Sellers.Count:
                cells.Add(new("seller off", Head("bookmark_btn_remove_seller"), () => View.PickRemoveSeller(p.Seller), Key: p.Sellers[p.Seller].Id));
                break;
            case MarketPageKind.Basket:
                cells.Add(new("tick all", (View.AllTicked ? "\u2713 " : "") + PhoneMarkup.Text(T("$s_meratmarket_check_selectall")), View.PickTickAll, p.Rows.Count > 0 ? null : T(p.Empty.Length > 0 ? p.Empty : "$s_meratmarket_text_empty_sales"), Look: View.AllTicked ? PhoneLook.CellOn : PhoneLook.Grey));
                break;
        }
        cells.Add(new("figure", T(Preview), OpenFigure));
        return cells;
    }

    string NoneTicked(MarketPage p) => p.Rows.Exists(static r => r.Picked) ? null : PhoneMarkup.Text(T("$s_meratmarket_check_selectall"));

    void BuildFoot(MarketPage p)
    {
        if (!HasFoot(p)) return;
        var foot = FootOf(goods);
        bool turns = Turns(p);
        var cells = Actions(p);
        if (p.Kind == MarketPageKind.Basket) cells.Add(new("buy ticked", Btn("buy"), () => View.PickBuyTicked(), NoneTicked(p), Look: PhoneLook.Yellow));
        if (cells.Count > 0) Kit.ButtonRow(goods.Parts, "foot", turns ? foot with { W = foot.W - TurnWidth - M.Gap } : foot, cells, M.S(40));
        if (turns) BuildTurn(goods, foot, p.Number, p.CanTurn(-1), p.CanTurn(1), on => View.PickPage(on ? 1 : -1), T("$s_ms2godot_mail_first_page"), T("$s_ms2godot_mail_last_page"));
    }

    MeratChoice[] genders;
    MeratChoice[] Genders => genders ??= [new(PhoneMarkup.Text(T("$s_meratmarket_radio_filter_gender_male")), 0), new(PhoneMarkup.Text(T("$s_meratmarket_radio_filter_gender_female")), 1), new(PhoneMarkup.Text(T("$s_meratmarket_radio_filter_gender_all")), 2)];

    /// <summary>A button with what is chosen; a tap opens the others.</summary>
    PhoneKit.Cell Choice(string name, IReadOnlyList<MeratChoice> list, int at, Action<int> pick) =>
        new(name, (uint)at < (uint)list.Count ? PhoneMarkup.Text(T(list[at].Label)) : "", () => ShowMenu(name + " list", goods, list.Select((c, i) => new PhoneKit.Cell(name + " " + Id(i), PhoneMarkup.Text(T(c.Label)), () => pick(i), Look: i == at ? PhoneLook.CellOn : PhoneLook.Grey)).ToArray(), M.S(620)));
}
