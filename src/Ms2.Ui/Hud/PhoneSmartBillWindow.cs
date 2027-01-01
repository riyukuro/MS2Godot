using Ms2.Ui.Phone;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>The bill of an offer for fingers: the item and what the shop says of it at the left, the price and the buttons at the right
/// thumb.</summary>
public sealed class PhoneSmartBillWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SideWidth = 1000, SlotSize = 260;
    public static readonly string[] Pictures = [PhoneBagWindow.MesoPicture];

    readonly PhoneArea goods, side;
    public PhoneArea Goods => goods;
    public PhoneArea Side => side;
    public SmartBillView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneSmartBillWindow(PhoneKit kit) : base(kit)
    {
        int g = M.Gap, wide = M.S(SideWidth);
        goods = AddArea("goods", Inside.X, Inside.W - wide - g, true);
        side = AddArea("side", Inside.Right - wide, wide, true);
        View.Moved = what => { if ((what & ~BillChange.Buttons) != 0) Mark(goods); Mark(side); };
        Take(View);
    }

    public override void Start() { SetTitle(T(SmartBillView.Title), null); MarkAll(); }
    public override bool Counting => View.Runs || base.Counting;
    public override void Advance(double dt) { base.Advance(dt); View.Run(dt); }

    protected override void Build(PhoneArea area)
    {
        if (area == goods) BuildGoods(); else if (area == side) BuildSide();
    }

    void BuildGoods()
    {
        var c = ContentOf(goods);
        var l = goods.List;
        int g = M.Gap, slot = Math.Max(M.S(SlotSize), M.Tap), x = slot + 3 * g, wide = c.W - x - g;
        l.Clear();
        (l.View, l.Rim, l.Row) = (new PhoneRect(c.X, c.Y, c.W, Inside.Bottom - g - c.Y), M.Rim, PhoneKit.LinePitch(M.S(42)));
        if (View.Item != null) l.Parts.Add(ItemAt("item", new PhoneRect(g, g, slot, slot), View.Item, goods));
        int y = g;
        foreach (var line in PhoneMarkup.Paragraphs(View.Name, PhoneKit.Gold)) y = Kit.Paragraph(l.Parts, "name", line, M.S(52), x, y, wide);
        y += g;
        foreach (var line in PhoneMarkup.Paragraphs(View.About, PhoneKit.White)) y = Kit.Paragraph(l.Parts, "about", line, M.S(42), x, y, wide);
        l.Content = Math.Max(y, slot + 2 * g);
        Barred(goods);
    }

    void BuildSide()
    {
        var c = ContentOf(side);
        var l = side.List;
        int g = M.Gap, size = M.S(46), pitch = PhonePrice.SumPitch(Kit);
        bool waits = View.Waits;
        l.Clear();
        Kit.ButtonRow(side.Parts, "buttons", FootOf(side),
        [
            new("cancel", T(SmartBillView.CancelLabel), View.PickCancel),
            new("ok", T(SmartBillView.OkLabel), View.PickOk, Look: waits ? PhoneLook.Off : PhoneLook.Yellow, Key: (waits ? "late " : "") + View.Cost, Again: waits),
        ], M.Big);
        (l.View, l.Rim, l.Row) = (new PhoneRect(c.X, c.Y, c.W, FootTop - g - c.Y), M.Rim, pitch);
        string label = PhoneMarkup.Text(T(SmartBillView.PriceLabel));
        if (View.ByMesos)
        {
            var p = new PhonePart { Name = "price", Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = new PhoneRect(0, g, c.W, pitch) };
            int middle = g + pitch / 2, coin = M.S(56), coinWide = (int)Math.Round(coin * Kit.Shape(PhoneBagWindow.MesoPicture)), right = c.W - g;
            p.Icons.Add(new PhoneIcon(PhoneBagWindow.MesoPicture, new PhoneRect(right - coinWide, middle - coin / 2, coinWide, coin)));
            int end = right - coinWide - g / 2;
            double room = Kit.Put(p, View.Cost, size, PhoneKit.White, end, middle, c.W * 0.6, align: PhoneAlign.Right);
            Kit.Put(p, label, M.S(42), PhoneKit.OnCell, g, middle, end - room - 2 * g);
            l.Parts.Add(p);
            l.Content = g + pitch;
        }
        else
        {
            // the name of an item needs its own lines
            var p = new PhonePart { Name = "price", Kind = PhoneKind.Text, Look = PhoneLook.None, Box = new PhoneRect(0, g, c.W, pitch) };
            Kit.Put(p, label, M.S(42), PhoneKit.OnCell, g, g + pitch / 2, c.W - 2 * g);
            l.Parts.Add(p);
            int y = g + pitch;
            foreach (var line in PhoneMarkup.Paragraphs(View.Cost, PhoneKit.White)) y = Kit.Paragraph(l.Parts, "cost", line, size, g, y, c.W - 2 * g);
            l.Content = y;
        }
        Barred(side);
    }
}
