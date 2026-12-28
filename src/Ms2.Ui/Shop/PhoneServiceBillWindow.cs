using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Shop;

/// <summary>The bill of a salon, of the dye workshop or of the wedding hall for fingers: what is done at the left, the sum, the coupon and
/// the buttons at the right thumb.</summary>
public sealed class PhoneServiceBillWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SideWidth = 1000, RowHigh = 150;
    public static readonly string[] Pictures = [];

    readonly PhoneArea rows, side;
    public PhoneArea Done => rows;
    public PhoneArea Side => side;
    public ServiceBillView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneServiceBillWindow(PhoneKit kit) : base(kit)
    {
        int g = M.Gap, wide = M.S(SideWidth);
        rows = AddArea("rows", Inside.X, Inside.W - wide - g, true);
        side = AddArea("side", Inside.Right - wide, wide, true);
        View.Moved = what => { if ((what & BillChange.Rows) != 0) Mark(rows); Mark(side); };
        Take(View);
    }

    public override void Start() { SetTitle(T(ServiceBillView.Title), null); MarkAll(); }
    public override bool Counting => View.Waits || base.Counting;
    public override void Advance(double dt) { base.Advance(dt); View.Run(dt); }

    protected override void Build(PhoneArea area)
    {
        if (area == rows) BuildRows(); else if (area == side) BuildSide();
    }

    void BuildRows()
    {
        var c = ContentOf(rows);
        c = new PhoneRect(c.X, c.Y, c.W, Inside.Bottom - M.Gap - c.Y);
        string name = PhoneMarkup.Text(View.Category);
        int g = M.Gap, size = M.S(42), pitch = PhoneKit.LinePitch(size), top = c.Y;
        if (!View.EachNamed && name.Length > 0)
        {
            rows.Parts.Add(Kit.Text("category", name, M.S(46), PhoneKit.Gold, c.X + g, top + pitch / 2 + g / 2, width: c.W - 2 * g));
            top += pitch + 2 * g;
        }
        int high = Rows(rows.List, new PhoneRect(c.X, top, c.W, c.Bottom - top), Math.Max(M.S(RowHigh), 2 * pitch + g), View.Rows.Count);
        for (int i = 0; i < View.Rows.Count; i++)
        {
            var (detail, price) = View.Rows[i];
            var card = Card("row " + Id(i), new PhoneRect(0, i * rows.List.Row, c.W, high), null);
            int middle = card.Box.Y + high / 2, begins = PhonePrice.Put(Kit, card, price, M.S(44), PhoneKit.White, c.W - M.TextMargin, middle, c.W * 0.35), room = begins - g - 2 * g;
            if (View.EachNamed)
            {
                Kit.Put(card, name, M.S(38), PhoneKit.Gold, 2 * g, card.Box.Y + high * 3 / 10, room, cut: true);
                Kit.Put(card, PhoneMarkup.Text(detail), size, PhoneKit.White, 2 * g, card.Box.Y + high * 7 / 10, room);
            }
            else Kit.Put(card, PhoneMarkup.Text(detail), size, PhoneKit.White, 2 * g, middle, room);
            rows.List.Parts.Add(card);
        }
        Barred(rows);
    }

    void BuildSide()
    {
        var c = ContentOf(side);
        var l = side.List;
        int g = M.Gap, bottom = FootTop - g;
        l.Clear();
        if (View.CouponText.Length > 0)
        {
            var box = new PhoneRect(c.X, bottom - M.Button, c.W, M.Button);
            var tick = Kit.Button("coupon", box, PhoneMarkup.Text(View.CouponText), View.PickCoupon, View.UsesCoupon ? PhoneLook.CellOn : PhoneLook.Cell, View.HasCoupon ? null : PhoneMarkup.Text(View.Warning), M.S(42));
            tick.Key = View.UsesCoupon ? "on" : "off";
            side.Parts.Add(tick);
            bottom = box.Y - g;
        }
        Kit.ButtonRow(side.Parts, "buttons", FootOf(side),
        [
            new("cancel", T(ServiceBillView.CancelLabel), View.PickCancel),
            new("ok", T(ServiceBillView.OkLabel), View.PickOk, Look: View.Waits ? PhoneLook.Off : PhoneLook.Yellow, Key: (View.Waits ? "late " : "") + View.Sum + View.UsesCoupon, Again: View.Waits),
        ], M.Big);
        (l.View, l.Rim, l.Row) = (new PhoneRect(c.X, c.Y, c.W, bottom - c.Y), M.Rim, PhonePrice.SumPitch(Kit));
        string total = PhoneMarkup.Text(T(ServiceBillView.TotalLabel));
        int y = PhonePrice.Sums(Kit, l.Parts, "sum", View.SumNames.Length > 0 ? View.SumNames : total, View.Sum, 0, c.W);
        if (View.Before.Length > 0)
        {
            var before = new PhonePart { Name = "before", Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = new PhoneRect(0, y, c.W, l.Row) };
            int from = PhonePrice.Put(Kit, before, View.Before, M.S(38), PhoneKit.Quiet, c.W - g, y + l.Row / 2, c.W * 0.5, struck: true);
            if (View.OfCafe) Kit.Put(before, PhoneMarkup.Text(T("$s_beauty_pcbang_sale")), M.S(36), PhoneKit.Yellow, g, y + l.Row / 2, from - 2 * g);
            l.Parts.Add(before);
            y += l.Row;
        }
        if (View.Warning.Length > 0)
            foreach (var line in PhoneMarkup.Paragraphs(View.Warning, PhoneKit.Bad)) y = Kit.Paragraph(l.Parts, "warning", line, M.S(38), g, y + g, c.W - 2 * g);
        l.Content = y;
        Barred(side);
    }
}
