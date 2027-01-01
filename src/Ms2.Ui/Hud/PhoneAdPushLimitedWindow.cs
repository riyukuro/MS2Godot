using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// A limited offer laid out for fingers: its picture and what is in it left, what it costs and how long it lasts right, the price on the
/// button at the thumb. The way out leaves the offer as its badge. What it shows and what a tap does is <see cref="LimitedOfferView"/>'s.
/// </summary>
public sealed class PhoneAdPushLimitedWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SideWidth = 1000;
    const string Boards = "uimeratmarketdialog#UIMeratMarketDialog_limited_";
    public static readonly string[] Pictures = [PhoneBagWindow.MesoPicture, PhoneBagWindow.MeratPicture, Boards + "bg1", Boards + "bg2"];

    readonly PhoneArea goods, side;
    public PhoneArea Goods => goods;
    public PhoneArea Side => side;
    public LimitedOfferView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneAdPushLimitedWindow(PhoneKit kit) : base(kit)
    {
        int g = M.Gap, wide = M.S(SideWidth);
        goods = AddArea("goods", Inside.X, Inside.W - wide - g, true);
        side = AddArea("side", Inside.Right - wide, wide, true);
        View.Moved = what =>
        {
            if ((what & PlacedMarks.Content) != 0) { SetTitle(TitleText, null); Mark(goods); }
            Mark(side);
        };
        Take(View);
    }

    string TitleText => View.Title.StartsWith("$s_", StringComparison.Ordinal) ? T(View.Title) : View.Title;

    public override void Start() { SetTitle(TitleText, null); MarkAll(); }
    public override bool Counting => View.Waits || base.Counting;
    public override void Advance(double dt) { base.Advance(dt); View.Run(dt); }

    protected override void Build(PhoneArea area)
    {
        if (View.Row is not { } r) return;
        if (area == goods) BuildGoods(r); else if (area == side) BuildSide(r);
    }

    void BuildGoods(MarketRow r)
    {
        var c = ContentOf(goods);
        int g = M.Gap, high = (int)Math.Round(c.W * MeratMarketWindow.CardHeight / MeratMarketWindow.CardWidth);
        var tip = View.GoodsTip() as IReadOnlyDictionary<string, object>;
        // the picture leaves room for what is in the offer
        high = Math.Min(high, tip != null ? (c.H - g) * 11 / 20 : c.H);
        int wide = (int)Math.Round(high * MeratMarketWindow.CardWidth / MeratMarketWindow.CardHeight);
        var board = new PhonePart { Name = "board", Kind = PhoneKind.Picture, Look = r.Ground.Length > 0 ? PhoneLook.None : PhoneLook.Field, Box = new PhoneRect(c.X + (c.W - wide) / 2, c.Y, wide, high) };
        if (r.Ground.Length > 0) board.Icons.Add(new PhoneIcon(r.Banner ? r.Ground : Boards + r.Ground, board.Box));
        else if (r.Icon.Length > 0)
        {
            int icon = high - 2 * g;
            board.Icons.Add(new PhoneIcon(r.Icon, new PhoneRect(board.Box.X + (wide - icon) / 2, board.Box.Y + g, icon, icon)));
        }
        goods.Parts.Add(board);
        goods.List.Clear();
        if (tip == null) return;
        Sheet.Clear();
        ItemSheet.Fill(Sheet, tip, "", "");
        int top = board.Box.Bottom + g;
        SheetLines(goods, Sheet, new PhoneRect(c.X, top, c.W, c.Bottom - top));
    }

    void BuildSide(MarketRow r)
    {
        var c = ContentOf(side);
        var l = side.List;
        int g = M.Gap;
        string note = !r.Gone ? "" : T(View.Cover ?? View.InsteadOfPrice);
        string why = View.CanBuy ? null : PhoneMarkup.Text(note);
        l.Clear();
        if (r.TwoPrices) Kit.ButtonRow(side.Parts, "buttons", FootOf(side), [Price("buy", false), Price("buy 2", true)], M.Big);
        else Kit.ButtonRow(side.Parts, "buttons", FootOf(side), [Price("buy", false)], M.Big);

        (l.View, l.Rim, l.Row) = (new PhoneRect(c.X, c.Y, c.W, FootTop - g - c.Y), M.Rim, PhoneKit.LinePitch(M.S(42)));
        int y = g, wide = c.W - 2 * g;
        foreach (var line in PhoneMarkup.Paragraphs(r.Name, PhoneKit.Gold)) y = Kit.Paragraph(l.Parts, "name", line, M.S(52), g, y, wide);
        y += g;
        foreach (var line in PhoneMarkup.Paragraphs(r.Desc, PhoneKit.White)) y = Kit.Paragraph(l.Parts, "about", line, M.S(42), g, y, wide);
        if (note.Length > 0)
        {
            y += g;
            foreach (var line in PhoneMarkup.Paragraphs(note, PhoneKit.Bad)) y = Kit.Paragraph(l.Parts, "note", line, M.S(42), g, y, wide);
        }
        if (r.Remain.Length > 0)
        {
            y += g;
            foreach (var line in PhoneMarkup.Paragraphs(r.Remain, PhoneKit.Yellow)) y = Kit.Paragraph(l.Parts, "remain", line, M.S(42), g, y, wide);
        }
        if (r.Price.Length > 0)
        {
            // the price before the sale; the one that is asked is on the button
            int pitch = PhonePrice.SumPitch(Kit);
            var p = new PhonePart { Name = "before", Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = new PhoneRect(0, y + g, c.W, pitch) };
            PhonePrice.Put(Kit, p, r.Price, M.S(42), PhoneKit.Quiet, c.W - g, p.Box.Y + pitch / 2, wide, struck: true);
            l.Parts.Add(p);
            y = p.Box.Bottom;
        }
        l.Content = y + g;
        Barred(side);

        PhoneKit.Cell Price(string name, bool second)
        {
            var (coin, text) = PhonePrice.Of(r.Free ? T(MarketRow.Receive) : second ? r.SalePrice2 : r.SalePrice, Kit);
            bool waits = View.Waits && why == null;
            return new(name, r.Free ? text : T("$s_marketbill_btn_buy") + "  " + text, () => View.PickBuy(second), why, coin, waits ? PhoneLook.Off : PhoneLook.Yellow,
                Key: FormattableString.Invariant($"{(waits ? "late " : "")}{MeratMarketWindow.PriceThing(r, second)}"), Again: waits);
        }
    }
}
