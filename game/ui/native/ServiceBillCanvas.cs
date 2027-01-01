using System.Linq;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;

namespace Ms2Godot.Ui.Native;

/// <summary>The bill of the salons, of the dye workshop and of the wedding hall drawn natively: the picture of <see cref="ServiceBillWindow"/>.</summary>
public sealed partial class ServiceBillCanvas : PlacedCanvas
{
    public const string Movie = "uibilldialog";
    const string Dialog = "bill_dialog", NamedRow = "bill_text_list", Plain = "bill_text_list2", Tick = "export_checkbox_white", Button = "export_btn_type_a";
    const string SumField = "m_sumPrice", NamesField = "m_sumPriceText", TotalField = "m_sumText", BeforeField = "m_originalPrice", WarningField = "m_warning";
    const string CafeTotal = "$s_bill_pcbang_total";
    /// <summary>The dialog's frame with a coupon.</summary>
    const int CouponFrame = 10;
    const float Gap = 3, TickRoom = 28;
    static readonly StringName NodeName = "ServiceBillCanvas";

    readonly ServiceBillWindow win;
    readonly ServiceBillView view;

    public ServiceBillCanvas(ServiceBillWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    static NativePicture Texts(NativePictures p) => p.Part(Dialog, "texts", static (n, _) => n is null or SumField or NamesField or TotalField or BeforeField or WarningField, CouponFrame, Transform2D.Identity);
    static NativePicture Line(NativePictures p) => p.Part(Dialog, "line", static (n, _) => n == "m_splitLine", 0, Transform2D.Identity);
    static NativePicture Strike(NativePictures p, float wide) => p.Fitted(Dialog, "m_saleStrike", 0, new Vector2(MathF.Ceiling(wide / StrikeStep) * StrikeStep, 2));
    const float StrikeStep = 8;
    static NativePicture Board(NativePictures p, string child, double width, double height) => p.Fitted(Dialog, child, 0, At(width, height));

    public static void Ask(NativePictures p)
    {
        Texts(p); Line(p); p.Get(NamedRow); p.Get(Plain);
        Board(p, "m_bg", ServiceBillWindow.W, ServiceBillWindow.CentredHeight); Board(p, "m_bgBlack", ServiceBillWindow.PaperWidth, 100); Board(p, "m_billBg", ServiceBillWindow.PaperWidth, 157);
        for (float w = StrikeStep; w <= 104; w += StrikeStep) Strike(p, w);
        Rests(p, Button); AskCheck(p, Tick);
    }

    protected override bool HasLight => false;

    int textSize = -1;
    protected override void Fill()
    {
        if (textSize != Settings.TextSize)
        {
            textSize = Settings.TextSize;
            win.MeasureBy(DetailHigh, SumHigh, () => BlockOf(Words(WarningField), view.Warning).Height, BlockOf(Named(pics.Get(Plain), "detail"), " ").Height + Rim);
        }
        base.Fill();
    }

    PictureText Words(string field) => Named(Texts(pics), field);
    /// <summary>A field has so much room around its text.</summary>
    const double Rim = 4;
    double DetailHigh(int row) => BlockOf(Named(pics.Get(NamedRow), "detail"), view.Rows[row].Detail).Height + Rim;
    double SumHigh() => new[] { (SumField, view.Sum), (NamesField, view.SumNames), (TotalField, assets.Str(view.OfCafe ? CafeTotal : ServiceBillView.TotalLabel)) }.Max(t => t.Item2.Length == 0 ? 0 : LayOut(Words(t.Item1), t.Item2).Height) + Rim;
    /// <summary>How wide the amounts are, without the dotted line between them.</summary>
    float AmountsWide(PictureText t) => view.Sum.Split('\n').Where(static line => !line.Contains("dotline", StringComparison.Ordinal)).Max(line => LayOut(t, line).Width);

    /// <summary>The field from that height on, as high as its text needs.</summary>
    static PictureText Down(PictureText t, double y, double height = 0) => t with { Rect = new Rect2(t.Rect.Position.X, (float)y, t.Rect.Size.X, height > 0 ? (float)height : t.Rect.Size.Y) };

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var paper = At(ServiceBillWindow.PaperX, ServiceBillWindow.PaperY);
        DrawPicture(back, Board(pics, "m_bg", ServiceBillWindow.W, win.Height), Vector2.Zero);
        DrawPicture(back, Board(pics, "m_bgBlack", ServiceBillWindow.PaperWidth, win.DarkEnd - ServiceBillWindow.PaperY), paper);
        DrawPicture(back, Board(pics, "m_billBg", ServiceBillWindow.PaperWidth, win.PaperEnd - ServiceBillWindow.PaperY), paper);
        DrawText(back, Texts(pics).Texts.First(static t => t.Name is null or ""), assets.Str(ServiceBillView.Title), Vector2.Zero);
        DrawRows(back);
        var line = Line(pics);
        DrawPicture(back, line, At(0, win.LineY - LineAt));
        DrawSum(back);
        if (view.Warning.Length > 0)
        {
            var t = Words(WarningField);
            DrawRich(back, Down(t, win.PaperEnd + ServiceBillWindow.WarningDown, ServiceBillWindow.WarningLine + win.WarningMore + 4), view.Warning, Vector2.Zero);
        }
    }

    /// <summary>Where the dialog's first frame has the line.</summary>
    const double LineAt = 117;

    void DrawRows(DrawLayer l)
    {
        var named = pics.Get(NamedRow);
        if (!view.EachNamed) Name(ServiceBillWindow.RowsY);
        for (int i = 0; i < view.Rows.Count; i++)
        {
            var (detail, price) = view.Rows[i];
            var at = At(ServiceBillWindow.RowsX, win.RowY(i));
            if (view.EachNamed)
            {
                float before = Price(named, at, price, 0);
                Name(win.RowY(i), before);
                var t = Named(named, "detail");
                DrawRich(l, t with { Rect = new Rect2(t.Rect.Position, new Vector2(t.Rect.Size.X, BlockOf(t, detail).Height + 4)) }, detail, at);
            }
            else
            {
                var words = pics.Get(Plain);
                // the price stands level with what it is for; the movie has it some pixels higher
                var t = Beside(Named(words, "detail"), 0, win.RowHigh - PlainFoot);
                float left = Price(words, at, price, win.RowHigh - PlainFoot);
                // the game's line ends with a break, which is no part of its width
                DrawTextWithin(l, t, detail.TrimEnd('\n'), at, Math.Min(t.Rect.Size.X - 4, left - Gap - (float)ServiceBillWindow.RowsX - t.Rect.Position.X - 2));
            }
        }

        void Name(double y, float until = 0)
        {
            var t = Named(named, "category");
            float x = (float)ServiceBillWindow.RowsX;
            DrawTextWithin(l, t, view.Category, At(x, y), Math.Min(t.Rect.Size.X - 4, until > 0 ? until - Gap - x - t.Rect.Position.X - 2 : 1000));
        }

        // returns where the price begins; without a height it stands where its field does
        float Price(NativePicture of, Vector2 at, string price, double high)
        {
            var t = Named(of, "price");
            if (high > 0)
            {
                // a coin in the line sets its text lower: the text is what stands level
                t = Beside(t, 0, high);
                var line = LayOut(t, price);
                if (line.Count > 0) t = t with { Rect = new Rect2(t.Rect.Position - new Vector2(0, line.Lines[0].Baseline), t.Rect.Size) };
            }
            DrawRich(l, t, price, at, shrinks: true);
            return at.X + t.Rect.End.X - 2 - Math.Min(t.Rect.Size.X - 4, LayOut(t, price).Width);
        }
    }

    void DrawSum(DrawLayer l)
    {
        double high = win.PaperEnd - win.SumY;
        var sum = Down(Words(SumField), win.SumY, high);
        var total = Down(Words(TotalField), win.SumY, high);
        string label = assets.Str(view.OfCafe ? CafeTotal : ServiceBillView.TotalLabel);
        DrawRich(l, sum, view.Sum, Vector2.Zero, shrinks: true);
        DrawRich(l, total, label, Vector2.Zero);
        float begins = sum.Rect.End.X - 2 - AmountsWide(sum), ends = total.Rect.Position.X + LayOut(total, label).Width + 10;
        if (view.SumNames.Length > 0)
        {
            // the names stand left of their amounts, as far to the right as they can
            var names = Words(NamesField);
            var block = LayOut(names, view.SumNames);
            float x = Math.Max(ends, Math.Min(NamesX, begins - Gap - block.Width));
            DrawRich(l, names with { Rect = new Rect2(x - 2, (float)win.SumY + 1, Math.Max(20, begins - Gap - x + 4), (float)high) }, view.SumNames, Vector2.Zero, shrinks: true);
        }
        if (view.Before.Length == 0) return;
        var old = Beside(Words(BeforeField), win.SumY, BlockOf(sum, " ").Height + 4);
        float wide = Math.Min(TextWidth(old, view.Before), begins - 2 * Gap - ends), from = begins - 2 * Gap - wide;
        if (wide < 10) return;
        old = old with { Rect = new Rect2(from - 2, old.Rect.Position.Y, wide + 4, old.Rect.Size.Y) };
        DrawTextWithin(l, old, view.Before, Vector2.Zero, wide + 1);
        var strike = Strike(pics, wide);
        DrawPicture(l, strike, new Vector2(from + (wide - MathF.Ceiling(wide / StrikeStep) * StrikeStep) / 2, old.Rect.GetCenter().Y - 1));
    }
    const float NamesX = 124;
    /// <summary>What a row under one name has under its text.</summary>
    const double PlainFoot = 7;

    protected override Face? FaceOf(in Place p) => (ServiceBillSpot)p.Part switch
    {
        ServiceBillSpot.Coupon => new(Tick, view.CouponText) { Selected = view.UsesCoupon, Room = Box(TickRoom, 0, ServiceBillWindow.TickWidth - TickRoom, ServiceBillWindow.TickHeight), Middle = true },
        ServiceBillSpot.Ok => new(Button, ServiceBillView.OkLabel) { State = view.Waits ? "disabled" : null },
        ServiceBillSpot.Cancel => new(Button, ServiceBillView.CancelLabel),
        _ => null,
    };
}
