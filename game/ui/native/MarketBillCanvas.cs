using Godot;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2.Ui.Shop;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The bill drawn natively: the picture of <see cref="MarketBillWindow"/>. A gift's two texts are the runtime's own fields and
/// draw themselves over it.</summary>
public sealed partial class MarketBillCanvas : PlacedCanvas
{
    public const string Movie = "uimarketbilldialog";
    const string Dialog = "UIMarketBillDialog", Item = Dialog + "_renderer_item", Option = Dialog + "_renderer_option", Price = Dialog + "_btn_price", Info = Dialog + "_additionalInfo";
    const string Back = "export_bg_06", Goods = "export_bg_goods", Icon = "export_market_icon", Radio = "export_radio", GoldBar = "export_scroll_gold";
    const string BuyButton = "export_btn_type_b_156", GiftButton = "export_btn_type_bb_156", GiveButton = "export_btn_type_a", NameBox = "export_input_name", MessageBox = "export_input_textarea";
    const string CountField = "m_textTotal", SumsField = "m_totalFee", NamesField = "m_totalFeeText", NoticeField = "m_notice", BacksField = "m_totalPayback", BackNamesField = "m_totalPaybackText";
    const string NameLabel = "m_textGiftCharName", MessageLabel = "m_textGiftMsg", ChancesBlock = "m_probabilityNotice";
    /// <summary>The dialog's frames for a purchase and for a gift, and an icon's ground of a player's design and of the shop's own goods.</summary>
    const int BuyFrame = 5, GiftFrame = 10, OfDesigner = 0, OfPremium = 10;
    const string ChancesText = "$s_marketbill_text_probability";
    const int PulseFrames = 80;
    const double BoxWide = 90, BoxHigh = 30;
    static readonly StringName NodeName = "MarketBillCanvas";

    readonly MarketBillWindow win;
    readonly MarketBillWindowHost host;
    readonly MarketBillView view;
    Part name, message;

    public MarketBillCanvas(MarketBillWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (this.host, win, view) = (host, host.Window, host.Window.View);
        Name = NodeName;
    }

    public MarketBillWindow Window => win;

    // ---- the pictures

    static NativePicture Texts(NativePictures p, int frame = BuyFrame) => p.Part(Dialog, "texts", static (n, _) => n is CountField or SumsField or NamesField or NoticeField or BacksField or BackNamesField or "m_title", frame, Transform2D.Identity);
    static NativePicture Labels(NativePictures p) => p.Part(Dialog, "labels", static (n, _) => n is NameLabel or MessageLabel, GiftFrame, Transform2D.Identity);
    static NativePicture ChancesOf(NativePictures p) => p.Part(Dialog, "chances", static (n, _) => n == ChancesBlock, BuyFrame, Transform2D.Identity);
    static NativePicture Line(NativePictures p) => p.Part(Option, "line", static (n, _) => n == null, 0, Transform2D.Identity);
    static NativePicture IconGround(NativePictures p, int frame) => ChildAt(p, Icon, "m_ugcTag", frame);
    static NativePicture BoxOf(NativePictures p, string symbol, int frame) => p.Get(symbol, frame, BoxScale(symbol));
    static NativePicture PulseOf(NativePictures p, string symbol, int f) => p.Get(symbol, p.State(symbol, "focused").End, BoxScale(symbol), f);
    static Transform2D BoxScale(string symbol) => Scaled(MarketBillWindow.BoxWidth / BoxWide, symbol == NameBox ? 1 : MarketBillWindow.MessageHigh / BoxHigh);
    static NativePicture Paper(NativePictures p, double lower) => p.Fitted(Dialog, "m_bgBill", 0, At(MarketBillWindow.W - 16, MarketBillWindow.PaperHeight + lower));

    /// <summary>Everything the window can show.</summary>
    public static void Ask(NativePictures p)
    {
        AskCommon(p, GoldBar, MarketBillWindow.BarWide, MarketBillWindow.RowsHigh - 2 * MarketBillWindow.Arrow, MarketBillWindow.PacksHigh - 2 * MarketBillWindow.Arrow);
        p.Stretch(Back, 100, 100); p.Stretch(Goods, 100, 100); Paper(p, 0);
        Texts(p); Labels(p); Line(p); ChancesOf(p);
        p.Get(Info); p.Get(Price); p.Get(Item);
        Only(p, Item, "m_starPoint"); Only(p, Item, "m_disableGift"); Only(p, Option, "m_sale");
        IconGround(p, OfDesigner); IconGround(p, OfPremium);
        foreach (string s in new[] { BuyButton, GiftButton, GiveButton, Radio }) Rests(p, s);
        AskStretched(p, DropDown, MarketBillWindow.DropWidth / DropDownWide);
        AskStretched(p, ListRow, (MarketBillWindow.DropWidth - 2) / ListRowWide);
        p.Get(ListGround);
        foreach (string s in new[] { NameBox, MessageBox })
        {
            Rests(p, s, f => BoxOf(p, s, f));
            for (int f = 0; f < PulseFrames; f++) PulseOf(p, s, f);
        }
    }

    // ---- the window

    /// <summary>The original's bill has no light running over its title.</summary>
    protected override bool HasLight => false;
    protected override string BarOf(int list) => GoldBar;
    protected override bool BarStays(int list) => list == 0 && !win.PacksShown;
    protected override bool TrackStays(int list) => false;

    protected override void Make()
    {
        base.Make();
        name = NewPart(NameBox, (int)BillSpot.Name, DrawTextBox);
        message = NewPart(MessageBox, (int)BillSpot.Message, DrawTextBox);
    }

    int textSize = -1;
    protected override void Fill()
    {
        if (textSize != Settings.TextSize)
        {
            textSize = Settings.TextSize;
            host.SetTextSize(textSize, SumsHigh, NoticeHigh, ChancesOf(pics).Texts.Count > 0);
        }
        base.Fill();
        if (view.Gifting) { Show(name, BoxState(BillSpot.Name, BillField.Name)); Show(message, BoxState(BillSpot.Message, BillField.Message)); }
        else { Hide(name); Hide(message); }
    }

    double SumsHigh() => Math.Max(HeightOf(SumsField, view.Fees), HeightOf(NamesField, view.FeeNames));
    double NoticeHigh() => Words(view.Notice).Length == 0 ? 0 : HeightOf(NoticeField, view.Notice);
    double HeightOf(string field, string html)
    {
        var t = Named(Texts(pics), field);
        return html.Length == 0 ? BlockOf(t, " ").Height : BlockOf(t, Words(html)).Height;
    }

    static PictureText In(PictureText t, double x, double y, double width, double height) => t with { Rect = Box(x, y, width, height) };

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        double lower = win.Lower, sums = MarketBillWindow.SumsHigh + win.SumsLower;
        DrawPicture(back, pics.Stretch(Back, (float)win.Width, (float)win.Height), Vector2.Zero);
        DrawPicture(back, pics.Stretch(Goods, (float)win.Width - 14, (float)((view.Gifting ? MarketBillWindow.MessageY + MarketBillWindow.MessageHigh + 4 : MarketBillWindow.PaperHeight + 1) + lower)), At(7, 7));
        DrawPicture(back, Paper(pics, lower), At(8, 8));
        var texts = Texts(pics);
        DrawText(back, Named(texts, "m_title"), assets.Str(view.Gifting ? "$s_marketbill_title_gift" : view.Kind == 4 ? "$s_marketbill_title_basket" : "$s_marketbill_title_buy"), Vector2.Zero);
        if (view.Kind != 4) DrawSums(back, texts, sums);
        // the original's lines are part of the paper: one over the packs, or two between the three rows without a need to scroll
        if (win.PacksShown) DrawPicture(back, Line(pics), At(MarketBillWindow.PacksX, MarketBillWindow.PacksY - 40));
        else if (view.Rows.Count <= 3) for (int i = 1; i < 3; i++) DrawPicture(back, Line(pics), At(MarketBillWindow.RowsX - 2, MarketBillWindow.RowsY + i * MarketBillWindow.RowPitch - 38));
        if (win.Chances)
        {
            var info = ChancesOf(pics);
            var at = At(0, win.ChancesY - MarketBillWindow.InfoY);
            DrawPicture(back, info, at);
            DrawTextWithin(back, info.Texts[0], assets.Str(ChancesText), at, info.Texts[0].Rect.Size.X - 4);
        }
        if (view.Extra.Length > 0)
        {
            var at = At(MarketBillWindow.ExtraX, MarketBillWindow.ExtraY + win.SumsLower);
            var info = pics.Get(Info);
            DrawPicture(back, info, at);
            var t = info.Texts[0];
            DrawRich(back, t with { Rect = new Rect2(t.Rect.Position, new Vector2((float)MarketBillWindow.ExtraWidth - 2 * t.Rect.Position.X, t.Rect.Size.Y)) }, view.Extra, at, middle: true, shrinks: true);
        }
        if (view.Notice.Length > 0)
            DrawRich(back, In(Named(texts, NoticeField), MarketBillWindow.NoticeX, MarketBillWindow.NoticeY + win.NoticeLower, MarketBillWindow.NoticeWidth, MarketBillWindow.NoticeHigh + lower - win.NoticeLower + 2), Words(view.Notice), Vector2.Zero);
        if (!view.Gifting) return;
        var labels = Labels(pics);
        Label(NameLabel, "$s_marketbill_text_gift_charname", MarketBillWindow.NameY, MarketBillWindow.FieldHeight);
        Label(MessageLabel, "$s_marketbill_text_gift_msg", MarketBillWindow.MessageY, MarketBillWindow.FieldHeight);

        // a label stands in one line with the text it names
        void Label(string field, string key, double y, double height)
        {
            var t = Beside(Named(labels, field), y + lower, height);
            DrawFitted(back, t, assets.Str(key), Vector2.Zero);
        }
    }

    void DrawSums(DrawLayer l, NativePicture texts, double high)
    {
        var count = Named(texts, CountField);
        var amounts = In(Named(texts, SumsField), MarketBillWindow.SumsX, MarketBillWindow.SumsY, MarketBillWindow.SumsWidth, high + 4);
        var names = Named(texts, NamesField);
        const double gap = 6;
        double from = MarketBillWindow.NamesX, shares = 1, end = MarketBillWindow.SumsX + MarketBillWindow.SumsWidth;
        // a name that would run into its amount begins further to the left, as far as the count beside it lets it
        var (named, paid) = (LayOut(names, view.FeeNames), LayOut(amounts, view.Fees));
        double least = view.Backs.Length > 0 ? from : count.Rect.Position.X + TextWidth(count, view.Count) + 14, over = 0;
        for (int i = 0; i < Math.Min(named.Lines.Length, paid.Lines.Length); i++) over = Math.Max(over, named.Lines[i].Width + gap + paid.Lines[i].Width - (end - from));
        from = Math.Max(Math.Min(from, least), from - over);
        for (int i = 0; i < Math.Min(named.Lines.Length, paid.Lines.Length); i++)
            if (named.Lines[i].Width > 0) shares = Math.Min(shares, (end - from - gap - paid.Lines[i].Width) / named.Lines[i].Width);
        double wide = shares < 1 ? named.Width * shares + 4 : named.Width + 8;
        DrawText(l, count, view.Count, Vector2.Zero);
        DrawRich(l, In(names, from, names.Rect.Position.Y, wide, high + 4), view.FeeNames, Vector2.Zero, shrinks: shares < 1);
        DrawRich(l, amounts, view.Fees, Vector2.Zero);
        if (view.Backs.Length == 0) return;
        DrawRich(l, Named(texts, BackNamesField), view.BackNames, Vector2.Zero, shrinks: true);
        var backs = Named(texts, BacksField);
        DrawRich(l, backs with { Rect = new Rect2(backs.Rect.Position, new Vector2(backs.Rect.Size.X, (float)(MarketBillWindow.SumsY + high - MarketBillWindow.BacksY) + 4)) }, view.Backs, Vector2.Zero);
    }

    // ---- the rows

    protected override void DrawRow(int list, int row, RowView v)
    {
        if (list == 1) { DrawPack(row, v); return; }
        var r = view.Rows[row];
        if (view.Rows.Count > 3 && row + 1 < view.Rows.Count) DrawPicture(v.Under, Line(pics), At(-2, MarketBillWindow.RowPitch - 38));
        DrawPicture(v.Under, IconGround(pics, r.MarketProduct?.Kind == 1 ? OfDesigner : OfPremium), At(0, 2));
        RowIcon(v, Box(7, 10, 70, 70), MarketBillView.IconOf(r));
        var texts = pics.Get(Item);
        DrawRich(v.Over, Named(texts, "m_itemName"), r.Name, Vector2.Zero, shrinks: true, freely: true);
        DrawRich(v.Over, Named(texts, "m_salePrice"), view.PriceOf(r.PayType, r.Price), Vector2.Zero, shrinks: true);
        if (r.SelectedOption.Length > 0 && (r.Options.Count == 0 || win.PacksShown))
            DrawTextWithin(v.Over, Named(texts, "m_selectedOption"), r.SelectedOption, Vector2.Zero, 136);
        if (r.StarPointText.Length > 0)
        {
            var star = Only(pics, Item, "m_starPoint");
            DrawPicture(v.Over, star, Vector2.Zero);
            DrawRich(v.Over, star.Texts[0], r.StarPointText, Vector2.Zero, shrinks: true);
        }
        if (!view.Greyed(r)) return;
        var cover = Only(pics, Item, "m_disableGift");
        DrawPicture(v.Over, cover, Vector2.Zero);
        DrawTextWithin(v.Over, cover.Texts[0], assets.Str("$s_marketbill_text_gift_disable"), Vector2.Zero, cover.Texts[0].Rect.Size.X - 4, middle: true);
    }

    /// <summary>A row of packs stands 4 lower in the movie's list, which squeezes it from 39 to 35. Here its letters keep their shape, and
    /// their middle stands where the movie's does.</summary>
    static double Squeezed(double middle) => 4 + middle * 35 / 39 - middle;
    static readonly Vector2 PriceAt = At(223.95, 7 + Squeezed(21)), OldPriceAt = At(223.95, 7 + Squeezed(17)), SaleAt = At(0, Squeezed(17));

    void DrawPack(int row, RowView v)
    {
        var o = view.Rows[0].Options[row];
        DrawPicture(v.Under, Line(pics), Vector2.Zero);
        var texts = pics.Get(Price);
        DrawRich(v.Over, Named(texts, "m_salePrice"), view.PriceOf(view.Rows[0].PayType, o.SalePrice), PriceAt, shrinks: true);
        if (o.SaleText.Length == 0) return;
        var sale = Only(pics, Option, "m_sale");
        DrawPicture(v.Under, sale, SaleAt);
        DrawTextWithin(v.Over, sale.Texts[0], o.SaleText, SaleAt, sale.Texts[0].Rect.Size.X - 4);
        // the price before the sale, struck through
        string before = AchieveTexts.Group(o.Price);
        var old = Named(texts, "m_originalPrice");
        DrawTextWithin(v.Over, old, before, OldPriceAt, old.Rect.Size.X - 4);
        DrawStrike(v.Over, old, before, OldPriceAt, 8, right: true, most: old.Rect.Size.X);
    }

    // ---- the buttons

    protected override Face? FaceOf(in Place p)
    {
        string off = win.Late(p.Part) ? "disabled" : null;
        int i = p.Index;
        switch ((BillSpot)p.Part)
        {
            case BillSpot.Close: return new Face(Exit);
            case BillSpot.Buy: return new Face(BuyButton, view.Kind == 4 ? "$s_marketbill_btn_basket" : "$s_marketbill_btn_buy") { State = off };
            case BillSpot.Gift: return new Face(GiftButton, "$s_marketbill_btn_gift") { State = off };
            case BillSpot.Give: return new Face(GiveButton, "$s_common_confirm") { State = off };
            case BillSpot.Option:
                var o = view.Rows[0].Options[i];
                return new Face(Radio, o.Label) { Selected = i == view.PackOf(view.Rows[0]), Off = At(16, 7), Room = Box(24, 2, o.SaleText.Length > 0 ? 92 : 184, 26) };
            case BillSpot.Pack:
                var r = view.Rows[i];
                return new Face(DropDown, view.PackOf(r) is >= 0 and var at ? r.Options[at].Label : "") { Wide = DropDownWide, Selected = win.Dropped == i };
            case BillSpot.PackRow:
                var d = win.DropBox;
                return new Face(ListRow, d.Rows[i].Label) { Wide = ListRowWide, Selected = i == d.At };
            default: return null;
        }
    }

    protected override void DrawBox(DrawLayer back, DrawLayer front)
    {
        var d = win.DropBox;
        DrawChoices(back, d.X, d.Y, d.Width, d.Rows.Count * MarketBillWindow.ChoiceHeight + 2);
    }

    // ---- the boxes of the two texts

    string BoxState(BillSpot spot, BillField field) => view.Focused == field ? "focused" : win.Hover.Part == (int)spot ? "over" : "default";

    void DrawTextBox(Part p)
    {
        var at = At(MarketBillWindow.BoxX, (p.Index == (int)BillSpot.Name ? MarketBillWindow.NameY : MarketBillWindow.MessageY) + win.Lower);
        if (p.State != "focused") { DrawPicture(p.Layer, BoxOf(pics, p.Symbol, p.Frame), at); return; }
        // the renderer plays the light's frames, nothing is drawn again for them
        double since = p.Layer.PulseSince(p.Symbol, Transform2D.Identity, at);
        for (int f = 0; f < PulseFrames; f++)
        {
            RenderingServer.CanvasItemAddAnimationSlice(p.Layer.Id, PulseFrames / Fps, f / Fps, (f + 1) / Fps, since);
            PulseOf(pics, p.Symbol, f).Draw(p.Layer.Id, at, Colors.White);
        }
    }
}
