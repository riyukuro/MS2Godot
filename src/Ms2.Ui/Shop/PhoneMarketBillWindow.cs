using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Shop;

/// <summary>
/// The bill laid out for fingers: what is bought at the left with its packs as large rows, the sums and the buttons at the right. The page of
/// a gift has its two texts at the top of the right side and its button in the title bar, where the phone's keyboard does not reach.
/// </summary>
public sealed class PhoneMarketBillWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2826;
    const double SideWidth = 1180, RowHigh = 210, PackWidth = 460;
    /// <summary>The pictures the window needs, loaded before it opens.</summary>
    public static readonly string[] Pictures = [PhoneBagWindow.MeratPicture, .. new[] { 3, 9 }.Select(static c => ShopController.CurrencyIcon(c, 0, true).Icon).Where(static n => n.Length > 0)];

    readonly PhoneArea goods, side;
    public MarketBillView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Goods => goods;
    public PhoneArea Side => side;

    public PhoneMarketBillWindow(PhoneKit kit) : base(kit)
    {
        int g = M.Gap, wide = M.S(SideWidth);
        goods = AddArea("goods", Inside.X, Inside.W - wide - g, true);
        side = AddArea("side", Inside.Right - wide, wide, true);
        View.Moved = Changes;
        Take(View);
        // the innermost first: a list of packs, a text that is written, the gift's page
        View.Back = () => PopupName != null && StepBack() || View.Leave() || View.LeaveGift() || StepBack();
        Place();
    }

    public override void Start() { Title(); MarkAll(); }
    void Title() => SetTitle(T(View.Gifting ? "$s_marketbill_title_gift" : View.Kind == 4 ? "$s_marketbill_title_basket" : "$s_marketbill_title_buy"), PhoneBagWindow.MeratPicture);

    void Changes(BillChange what)
    {
        if ((what & BillChange.Page) != 0)
        {
            if (PopupName != null) ClosePopup();
            side.List.Scroll.Jump(0);
            Title();
            OwnEdges = View.Gifting ? new PhoneRect(side.Box.X, 0, CloseEdges.X - M.Gap - side.Box.X, M.Button) : default;
            Mark(Bar);
        }
        if ((what & BillChange.Rows) != 0) { Mark(goods); Mark(Bar); }
        if (View.Gifting && (what & BillChange.Buttons) != 0) Mark(Bar);
        if ((what & (BillChange.Page | BillChange.Fields)) != 0) Place();
        Mark(side);
    }

    public override bool Counting => View.Waits || base.Counting;
    public override void Advance(double dt) { base.Advance(dt); View.Run(dt); }
    PhoneLook LookOf(PhoneLook look) => View.Waits ? PhoneLook.Off : look;

    /// <summary>What a press on a buying button is for: the prices that show, on a button that is on. When they change under the finger, it does nothing.</summary>
    string Priced => (View.Waits ? "late " : "") + string.Join(' ', View.Rows.Select(static r => FormattableString.Invariant($"{r.SerialId}:{r.Option}:{r.PayType}:{r.Price}")));

    protected override void BuildOwn(PhoneRect box)
    {
        if (!View.Gifting) return;
        var give = Kit.Button("give", box, T("$s_marketbill_btn_gift"), View.PickGive, LookOf(PhoneLook.Yellow), null, M.Big, row: "title bar");
        give.Key = Priced;
        Bar.Parts.Add(give);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == goods) BuildGoods();
        else if (area == side) BuildSide();
    }

    // ---- what is bought

    void BuildGoods()
    {
        var c = ContentOf(goods);
        var l = goods.List;
        int g = M.Gap;
        l.Clear();
        (l.Bar, l.View, l.Content) = (default, default, 0);
        if (View.Rows.Count == 0) return;
        bool packs = View.Rows.Count == 1 && View.Rows[0].Options.Count > 0;
        if (packs)
        {
            // the one thing stands still over its packs
            int first = Math.Max(M.S(RowHigh), M.Tap + 2 * g);
            AddRow(goods.Parts, 0, new PhoneRect(c.X, c.Y, c.W, first), true);
            BuildPacks(View.Rows[0], new PhoneRect(c.X, c.Y + first + g, c.W, c.Bottom - c.Y - first - g));
        }
        else
        {
            int high = Rows(l, c, Math.Max(M.S(RowHigh), M.Tap + 2 * g), View.Rows.Count);
            for (int i = 0; i < View.Rows.Count; i++) AddRow(l.Parts, i, new PhoneRect(0, i * l.Row, c.W, high), false);
        }
        Barred(goods);
    }

    void AddRow(List<PhonePart> into, int row, PhoneRect box, bool alone)
    {
        var r = View.Rows[row];
        bool off = View.Greyed(r);
        int g = M.Gap, slot = box.H - 2 * g;
        var card = Card("row " + Id(row), box, null);
        into.Add(card);
        var picture = Kit.SlotAt("picture " + Id(row), 0, new PhoneRect(box.X + g, box.Y + g, slot, slot), () => Tell(row));
        if (MarketBillView.IconOf(r) is { Length: > 0 } icon) picture.Icons.Add(new PhoneIcon(icon, picture.Box.Less(M.S(12))));
        into.Add(picture);
        bool packs = !alone && !off && r.Options.Count > 0;
        int x = picture.Box.Right + g, right = box.Right - (packs ? M.S(PackWidth) + 2 * g : M.TextMargin), second = box.Y + box.H * 2 / 3;
        double room = right - x;
        Kit.Put(card, PhoneMarkup.Text(r.Name), M.S(42), off ? PhoneKit.OffInk : PhoneKit.White, x, box.Y + box.H / 3, room, cut: true);
        if (off) { Kit.Put(card, PhoneMarkup.Text(T("$s_marketbill_text_gift_disable")), M.S(38), PhoneKit.Bad, right, second, room, align: PhoneAlign.Right); return; }
        int price = PhonePrice.Put(Kit, card, View.PriceOf(r.PayType, r.Price), M.S(44), PhoneKit.White, right, second, room * 0.45);
        string under = PhoneMarkup.Text(r.SelectedOption);
        if (packs)
        {
            into.Add(Kit.Button("pack " + Id(row), new PhoneRect(right + g, box.Y + (box.H - M.Button) / 2, M.S(PackWidth), M.Button), under, () => OpenPacks(row), size: M.S(38)));
            under = "";
        }
        if (r.StarPointText.Length > 0) under = under.Length > 0 ? under + "  " + PhoneMarkup.Text(r.StarPointText) : PhoneMarkup.Text(r.StarPointText);
        Kit.Put(card, under, M.S(36), PhoneKit.Quiet, x, second, price - g - x, cut: true);
    }

    void BuildPacks(MarketBillRow r, PhoneRect view)
    {
        int at = View.PackOf(r), high = Rows(goods.List, view, M.Button, r.Options.Count), g = M.Gap;
        for (int i = 0; i < r.Options.Count; i++)
        {
            int n = i;
            var o = r.Options[i];
            var p = Card("pack option " + Id(i), new PhoneRect(0, i * goods.List.Row, view.W, high), () => View.PickPack(0, n), i == at ? PhoneLook.CardOn : PhoneLook.Card);
            (p.Chosen, p.Key) = (i == at, Id(o.Id));
            int middle = p.Box.Y + high / 2, right = view.W - M.TextMargin, x = 2 * g;
            double name = Kit.Put(p, PhoneMarkup.Text(o.Label), M.S(42), PhoneKit.White, x, middle, view.W * 0.35, cut: true);
            int from = PhonePrice.Put(Kit, p, View.PriceOf(r.PayType, o.SalePrice), M.S(44), PhoneKit.White, right, middle, view.W * 0.25);
            if (o.SaleText.Length > 0)
            {
                from = PhonePrice.Put(Kit, p, AchieveTexts.Group(o.Price), M.S(34), PhoneKit.Quiet, from - 2 * g, middle, view.W * 0.15, struck: true);
                Kit.Put(p, PhoneMarkup.Text(o.SaleText), M.S(36), PhoneKit.Yellow, (int)(x + name + 2 * g), middle, from - 2 * g - (x + name + 2 * g), cut: true);
            }
            goods.List.Parts.Add(p);
        }
    }

    void OpenPacks(int row)
    {
        var r = View.Rows[row];
        int at = View.PackOf(r);
        ShowMenu("packs", goods, r.Options.Select((o, i) =>
        {
            var (coin, text) = PhonePrice.Of(View.PriceOf(r.PayType, o.SalePrice), Kit);
            return new PhoneKit.Cell("pack option " + Id(i), PhoneMarkup.Text(o.Label) + "  " + text, () => View.PickPack(row, i), Icon: coin, Look: i == at ? PhoneLook.CellOn : PhoneLook.Grey);
        }).ToList(), M.S(900));
    }

    void Tell(int row) { if (TipOf(row) is { } tip) ShowTip(row, tip); }
    /// <summary>The tooltip of a row, null for none.</summary>
    public Func<int, IDictionary<string, object>> TipOf = static _ => null;

    void ShowTip(int row, IDictionary<string, object> tip)
    {
        if (tip is not IReadOnlyDictionary<string, object> item || !item.ContainsKey("itemName")) return;
        Sheet.Clear();
        ItemSheet.Fill(Sheet, item, "", "");
        Sheet.Slot = 0;
        string icon = MarketBillView.IconOf(View.Rows[row]);
        ShowSheet(goods, p => { if (icon.Length > 0) p.Icons.Add(new PhoneIcon(icon, p.Box.Less(M.S(12)))); });
    }

    // ---- the sums and the buttons

    void BuildSide()
    {
        var c = ContentOf(side);
        var l = side.List;
        int g = M.Gap, top = c.Y;
        l.Clear();
        (l.Bar, l.View, l.Content) = (default, default, 0);
        if (View.Gifting) top = BuildForm();
        BuildButtons();
        var view = new PhoneRect(c.X, top, c.W, FootTop - g - top);
        l.View = view;
        l.Rim = M.Rim;
        int y = 0, size = M.S(42), pitch = Math.Max(PhoneKit.LinePitch(size), M.S(60)), right = view.W - g;
        if (View.Kind != 4)
        {
            if (View.Count.Length > 0) { l.Parts.Add(Kit.Text("count", PhoneMarkup.Text(View.Count), size, PhoneKit.Gold, g, y + pitch / 2, width: view.W - 2 * g)); y += pitch + g / 2; }
            y = Sums("sum", View.FeeNames, View.Fees, y);
            if (View.Backs.Length > 0) y = Sums("back", View.BackNames, View.Backs, y + g);
        }
        Paragraphs("event", View.Extra, PhoneKit.Yellow, M.S(38));
        Paragraphs("notice", View.Notice.StartsWith('$') ? T(View.Notice) : View.Notice, PhoneKit.Quiet, M.S(36));
        l.Content = y;
        l.Row = pitch;
        Barred(side);

        void Paragraphs(string name, string html, uint color, int letters)
        {
            if (html.Length == 0) return;
            y += g;
            foreach (var line in PhoneMarkup.Paragraphs(html, color)) y = Kit.Paragraph(l.Parts, name, line, letters, g, y, view.W - 2 * g);
        }

        // each amount in one line with what it is an amount of
        int Sums(string name, string names, string amounts, int from)
        {
            var (what, much) = (PhoneMarkup.Paragraphs(names, PhoneKit.OnCell), PhoneMarkup.Paragraphs(amounts, PhoneKit.White));
            int lines = Math.Max(what.Count, much.Count);
            for (int i = 0; i < lines; i++)
            {
                if (i >= much.Count && (i >= what.Count || what[i].All(static r => r.Icon == null && r.Text.Trim().Length == 0))) continue;
                var p = new PhonePart { Name = name + " " + Id(i), Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = new PhoneRect(0, from, view.W, pitch) };
                // the client's own dotted line between amounts
                if (i < much.Count && much[i].Any(static r => r.Icon != null && r.Icon.Contains("dotline", StringComparison.Ordinal)) || i < what.Count && what[i].Any(static r => r.Icon != null && r.Icon.Contains("dotline", StringComparison.Ordinal)))
                {
                    p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, new PhoneRect(g, from + g / 2, right - g, Math.Max(2, M.S(3))), PhoneKit.Quiet));
                    p.Box = new PhoneRect(0, from, view.W, g + 2);
                    l.Parts.Add(p);
                    from += p.Box.H;
                    continue;
                }
                int middle = from + pitch / 2, begins = i < much.Count ? PhonePrice.Put(Kit, p, much[i], M.S(46), PhoneKit.White, right, middle, view.W * 0.5) : right;
                if (i < what.Count) Kit.Put(p, string.Concat(what[i].Select(static r => r.Text)), size, PhoneKit.OnCell, g, middle, begins - 2 * g);
                l.Parts.Add(p);
                from += pitch;
            }
            return from;
        }
    }

    void BuildButtons()
    {
        var cells = new List<PhoneKit.Cell>();
        if (View.Gifting) cells.Add(new("back", T("$s_marketbill_title_buy"), () => View.LeaveGift()));
        else
        {
            if (View.CanGift) cells.Add(new("gift", T("$s_marketbill_btn_gift"), View.PickGift, Look: LookOf(PhoneLook.Grey), Key: View.Waits ? "late" : null));
            var (coin, text) = View.Rows.Count == 1 && View.Kind != 4 ? PhonePrice.Of(View.PriceOf(View.Rows[0].PayType, View.Rows[0].Price), Kit) : (null, "");
            string buy = T(View.Kind == 4 ? "$s_marketbill_btn_basket" : "$s_marketbill_btn_buy");
            cells.Add(new("buy", text.Length > 0 ? buy + "  " + text : buy, View.PickBuy, Icon: coin, Look: LookOf(PhoneLook.Yellow), Key: Priced));
        }
        Kit.ButtonRow(side.Parts, "buttons", FootOf(side), cells, M.Big);
    }

    // ---- the two texts of a gift

    public int NameSize => M.S(46);
    public int MessageSize => M.Text(42);
    public int MessagePitch => M.Text(58);
    PhoneRect name, message;
    /// <summary>The boxes of the texts are elsewhere.</summary>
    public Action PlacesChanged = static () => { };
    public PhoneRect BoxOf(BillField f) => f == BillField.Name ? name : message;
    /// <summary>Where a text itself stands in its box.</summary>
    public PhoneRect TextBoxOf(BillField f)
    {
        var b = BoxOf(f);
        int edge = 2 * M.Gap;
        return f == BillField.Name ? new PhoneRect(b.X + edge, b.Y, b.W - 2 * edge, b.H) : new PhoneRect(b.X + edge, b.Y + (b.H - 2 * MessagePitch) / 2, b.W - 2 * edge, 2 * MessagePitch);
    }

    void Place()
    {
        if (!View.Gifting) return;
        var c = ContentOf(side);
        name = new PhoneRect(c.X, c.Y, c.W, M.Button);
        message = new PhoneRect(c.X, name.Bottom + M.Gap, c.W, Math.Max(M.Button, 2 * MessagePitch + 2 * M.Gap));
        PlacesChanged();
    }

    /// <summary>Returns where the sums begin.</summary>
    int BuildForm()
    {
        Text(BillField.Name, "name", "$s_marketbill_text_gift_charname", View.Name, NameSize, name.Y + name.H / 2);
        var p = Text(BillField.Message, "message", "$s_marketbill_text_gift_msg", "", MessageSize, TextBoxOf(BillField.Message).Y + MessagePitch / 2);
        if (View.Focused != BillField.Message && View.Message.Length > 0)
        {
            var t = TextBoxOf(BillField.Message);
            var lines = Kit.Wrap([new PhoneRun(View.Message.Replace('\r', ' ').Replace('\n', ' '), PhoneKit.White)], MessageSize, t.W);
            for (int i = 0; i < Math.Min(2, lines.Count); i++) p.Texts.AddRange(Kit.Line("message", lines[i], MessageSize, t.X, t.Y + i * MessagePitch, MessagePitch).Texts);
        }
        return message.Bottom + 2 * M.Gap;

        PhonePart Text(BillField f, string name, string label, string text, int size, int middle)
        {
            var part = new PhonePart { Name = name, Kind = PhoneKind.Field, Look = PhoneLook.Field, Box = BoxOf(f), Tap = () => View.FocusOn(f), Chosen = View.Focused == f };
            var t = TextBoxOf(f);
            // a text that is written is drawn by its field, an empty one shows what belongs there
            if (View.Focused != f && (f == BillField.Name ? text : View.Message) is { Length: 0 }) Kit.Put(part, T(label), size, PhoneKit.InField, t.X, middle, t.W, cut: true);
            else if (View.Focused != f && text.Length > 0) Kit.Put(part, text, size, PhoneKit.White, t.X, middle, t.W, cut: true);
            side.Parts.Add(part);
            return part;
        }
    }
}
