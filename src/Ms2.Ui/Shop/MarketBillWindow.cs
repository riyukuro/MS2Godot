using Ms2.Ui.Hud;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Shop;

public enum BillSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Row, Pack, PackRow, Option, Name, Message, Buy, Gift, Give, Chances,
}

/// <summary>
/// The bill for a mouse, in the places of the original's: the rows, the packs of a single one under it, the sums, the notice and the
/// buttons. It is as high as its sums and its notice need, and the gift's page has the two texts below. What it shows and what a press
/// reports are <see cref="MarketBillView"/>'s.
/// </summary>
public sealed class MarketBillWindow : PlacedWindow
{
    public const double W = 486, BaseHeight = 544, GiftHeight = 131;
    /// <summary>The original stands as if it had this height whatever it shows, so the window stays where it is when it grows.</summary>
    public const double CentredHeight = 540;
    public const double RowsX = 26, RowsY = 70, RowWidth = 416, RowHeight = 88, RowPitch = 92, RowsHigh = 272;
    public const double BarX = 442, BarWide = 22, Arrow = 22;
    public const double PacksX = 30, PacksY = 167, PackWidth = 409, PackHeight = 39, PacksHigh = 195;
    public const double DropX = 285, DropY = 52, DropWidth = 120, FieldHeight = 30, ChoiceHeight = 26;
    /// <summary>The sums, the notice under them and a line of an event between both. All below stands as much lower as they are higher than
    /// one line of sums and a notice of three are.</summary>
    public const double SumsX = 187, SumsY = 375, SumsWidth = 275, NamesX = 248, CountX = 24, BacksX = 24, BackNamesY = 408, BacksY = 429, SumsHigh = 28, NoticeHigh = 64;
    public const double NoticeX = 24, NoticeY = 404, NoticeWidth = 438, ExtraX = 12, ExtraY = 402, ExtraWidth = 462, ExtraHigh = 41, PaperHeight = 479;
    /// <summary>The words about chances, which only the Korean version has, stand left under the count.</summary>
    public const double InfoX = 19.5, InfoY = 431, InfoHigh = 27, InfoWide = 213;
    public const double ButtonY = 493, ButtonWidth = 156, ButtonHeight = 42, GiveY = 623, GiveWidth = 106;
    public const double NameY = 496, MessageY = 536, BoxX = 160, BoxWidth = 306, MessageHigh = 70, TextRim = 7;
    const double SumLine = 32, SumsRoom = 8, NoticeRoom = 3;

    static readonly PressSounds sounds = PressSounds.Of(
        (BillSpot.None, "nothing"), (BillSpot.Chances, "a line of text"), (BillSpot.Body, "the panel"), (BillSpot.Bar, "the title bar"), (BillSpot.Track, "the bar's groove"), (BillSpot.Row, "a row of the bill"),
        (BillSpot.Name, "a text field"), (BillSpot.Message, "a text field"));

    public MarketBillView View { get; }

    public MarketBillWindow(MarketBillView view) : base(2)
    {
        View = view;
        view.CentredSize = (W, CentredHeight);
        view.Moved = Moved;
        view.Back = CloseOver;
        Rows.Hide(); Packs.Hide();
    }

    public RowList Rows => Lists[0];
    /// <summary>The packs of a bill with one row stand under it, each with its price.</summary>
    public RowList Packs => Lists[1];
    /// <summary>Only a bill of one row has the room for them; else a row shows its pack in a list that drops down.</summary>
    public bool PacksShown => View.Rows.Count == 1 && View.Rows[0].Options.Count > 0;

    public override double Width => W;
    public override double Height => BaseHeight + Lower + (View.Gifting ? GiftHeight : 0);
    public override double BarHeight => 55;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    /// <summary>The window has another height.</summary>
    public Action Resized = static () => { };

    Func<double> sums;
    Func<double> notice;
    /// <summary>How high the sums and the notice are as they are drawn; until the drawing says so it goes by their lines. The notice of a
    /// version that has none is 0 high.</summary>
    public void MeasureBy(Func<double> sums, Func<double> notice, bool chances) { (this.sums, this.notice, Chances) = (sums, notice, chances); Measure(); Relay(); }
    /// <summary>The version tells where the chances are published.</summary>
    public bool Chances { get; private set; }
    /// <summary>Where those words stand: under what a lucky draw gives back when it gives something.</summary>
    public double ChancesY { get; private set; } = InfoY;

    static int Lines(string s) => s.Count(static c => c == '\n') + 1;
    /// <summary>How much lower the notice stands.</summary>
    public double NoticeLower { get; private set; }
    /// <summary>How much lower all that is under the notice stands.</summary>
    public double Lower { get; private set; } = NoticeRoom - NoticeHigh;
    public double SumsLower { get; private set; }

    double height = BaseHeight + NoticeRoom - NoticeHigh;
    void Measure()
    {
        double high = View.Kind == 4 ? SumsHigh : (sums?.Invoke() ?? SumLine * Lines(View.Fees) - 4) + SumsRoom;
        double noticed = notice?.Invoke() ?? 0;
        ChancesY = View.Backs.Length > 0 ? BacksY + SumLine * Lines(View.Backs) : InfoY;
        // what a lucky draw gives back stands left of the sums, under their count
        if (View.Backs.Length > 0) high = Math.Max(high, BacksY - SumsY + SumLine * Lines(View.Backs));
        if (Chances && View.Kind != 4 && (View.Backs.Length > 0 || View.Extra.Length > 0 || noticed > 0)) high = Math.Max(high, ChancesY + InfoHigh - NoticeY + SumsHigh);
        SumsLower = Math.Max(0, high - SumsHigh);
        NoticeLower = SumsLower + (View.Extra.Length > 0 ? ExtraHigh + 2 : 0);
        Lower = NoticeLower + noticed + NoticeRoom - NoticeHigh;
        if (Math.Abs(height - Height) < 0.01) return;
        height = Height;
        Resized();
    }

    void Moved(BillChange what)
    {
        var m = what == BillChange.Buttons ? PlacedMarks.States : PlacedMarks.States | PlacedMarks.Content;
        if ((what & BillChange.Page) != 0) { Dropped = -1; Fill(); m |= PlacedMarks.Scrolled; }
        if ((what & (BillChange.Page | BillChange.Sums)) != 0) Measure();
        if ((what & BillChange.Rows) != 0) { Rows.MarkAll(); Packs.MarkAll(); m |= PlacedMarks.Scrolled; }
        Relay(m);
    }

    void Fill()
    {
        Rows.Place(RowsX, RowsY, RowWidth, PacksShown ? RowHeight : RowsHigh);
        Rows.Bar.Place(BarX, RowsY, BarWide, Arrow, RowsHigh - 2 * Arrow);
        Rows.SetRows(View.Rows.Count, RowPitch, end: RowHeight - RowPitch);
        if (!PacksShown) { Packs.Hide(); return; }
        Packs.Place(PacksX, PacksY, PackWidth, PacksHigh);
        Packs.Bar.Place(BarX, PacksY, BarWide, Arrow, PacksHigh - 2 * Arrow);
        Packs.SetRows(View.Rows[0].Options.Count, PackHeight);
        Packs.Show(View.PackOf(View.Rows[0]), PackHeight);
    }

    public Place? PlaceOf(BillSpot part, int index = 0) => PlaceOf(new PlaceHit((int)part, index));

    /// <summary>What a press on a buying button is for: the prices that show, on a button that is on. After a change of them a held mouse means nothing.</summary>
    long Priced => View.Rows.Aggregate(HashCode.Combine(View.Gifting, View.Waits), static (h, r) => HashCode.Combine(h, r.SerialId, r.Option, r.PayType, r.Price));

    protected override bool Runs => View.Waits;
    protected override void Run(double dt) => View.Run(dt);
    /// <summary>The button cannot be pressed yet.</summary>
    public bool Late(int part) => View.Waits && (BillSpot)part is (BillSpot.Buy or BillSpot.Gift or BillSpot.Give);
    public override string PressSound(double x, double y) => Late(HitTest(x, y).Part) ? null : base.PressSound(x, y);

    void Put(PlaceList into, BillSpot part, int index, double x, double y, double w, double h, long thing = 0, bool pad = true, bool finger = true) =>
        into.Add((int)part, index, x, y, w, h, thing, finger: finger ? FingerHit.Target : FingerHit.None, pad: pad);

    protected override void Lay(PlaceList into)
    {
        into.Begin(0);
        for (int i = Rows.First; i < Rows.End; i++)
        {
            into.In(i);
            double y = Rows.YOf(i);
            Put(into, BillSpot.Row, i, RowsX, y, RowWidth, RowHeight, View.Rows[i].SerialId, pad: View.Rows[i].Options.Count == 0, finger: false);
            if (!PacksShown && View.Rows[i].Options.Count > 0) into.Add((int)BillSpot.Pack, i, RowsX + DropX, y + DropY, DropWidth, FieldHeight, View.Rows[i].SerialId, off: View.Greyed(View.Rows[i]));
        }
        if (PacksShown)
        {
            into.Begin(1);
            for (int i = Packs.First; i < Packs.End; i++) { into.In(i); Put(into, BillSpot.Option, i, PacksX, Packs.YOf(i), PackWidth, PackHeight, View.Rows[0].Options[i].Id); }
        }
        into.Begin();
        double x = View.CanGift ? 86 : (W - ButtonWidth) / 2;
        if (View.Gifting)
        {
            Put(into, BillSpot.Name, 0, BoxX, NameY + Lower, BoxWidth, FieldHeight);
            Put(into, BillSpot.Message, 0, BoxX, MessageY + Lower, BoxWidth, MessageHigh);
            Put(into, BillSpot.Give, 0, (W - GiveWidth) / 2, GiveY + Lower, GiveWidth, ButtonHeight, Priced);
        }
        else
        {
            Put(into, BillSpot.Buy, 0, x, ButtonY + Lower, ButtonWidth, ButtonHeight, Priced);
            if (View.CanGift) Put(into, BillSpot.Gift, 0, W - x - ButtonWidth, ButtonY + Lower, ButtonWidth, ButtonHeight, View.Waits ? 1 : 0);
        }
        Put(into, BillSpot.Close, 0, 441, 21, 26, 27);
        if (Chances) Put(into, BillSpot.Chances, 0, InfoX, ChancesY, InfoWide, InfoHigh, pad: false, finger: false);
        if (Dropped < 0) return;
        var d = DropBox;
        into.Above(false);
        for (int i = 0; i < d.Rows.Count; i++) Put(into, BillSpot.PackRow, i, d.X + 1, d.Y + 1 + i * ChoiceHeight, d.Width - 2, ChoiceHeight, d.Rows[i].Id);
    }

    // ---- the list that drops down from a row

    /// <summary>The row whose packs are open, -1 for none.</summary>
    public int Dropped { get; private set; } = -1;
    public (double X, double Y, double Width, IReadOnlyList<MarketBillOption> Rows, int At) DropBox
    {
        get
        {
            if ((uint)Dropped >= (uint)View.Rows.Count) return (0, 0, 0, [], -1);
            var r = View.Rows[Dropped];
            double y = Rows.YOf(Dropped) + DropY, high = r.Options.Count * ChoiceHeight + 2;
            // one that would reach below the window opens upwards
            y = y + FieldHeight + 1 + high <= (View.Gifting ? NameY + Lower - 4 : Height) ? y + FieldHeight + 1 : Math.Max(0, y - 1 - high);
            return (RowsX + DropX, y, DropWidth, r.Options, View.PackOf(r));
        }
    }

    protected override bool CloseOver()
    {
        if (Dropped < 0) return false;
        Dropped = -1;
        Relay();
        return true;
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((BillSpot)hit.Part)
        {
            case BillSpot.Pack when !View.Greyed(View.Rows[hit.Index]):
                int row = Dropped == hit.Index ? -1 : hit.Index;
                Dropped = row;
                Relay();
                break;
            case BillSpot.PackRow: (row, Dropped) = (Dropped, -1); View.PickPack(row, hit.Index); Relay(); break;
            case BillSpot.Option: View.PickPack(0, hit.Index); break;
            case BillSpot.Name: if (View.Focused != BillField.Name) View.FocusOn(BillField.Name); break;
            case BillSpot.Message: if (View.Focused != BillField.Message) View.FocusOn(BillField.Message); break;
            case BillSpot.Buy: View.PickBuy(); break;
            case BillSpot.Gift: View.PickGift(); break;
            case BillSpot.Give: View.PickGive(); break;
        }
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (BillSpot)hit.Part switch
    {
        BillSpot.Row => null,
        BillSpot.Buy => View.Kind == 4 ? "$s_marketbill_btn_basket" : "$s_marketbill_btn_buy",
        BillSpot.Gift => "$s_marketbill_btn_gift",
        BillSpot.Name or BillSpot.Message => "type",
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => ((int)(View.Gifting ? BillSpot.Name : PacksShown ? BillSpot.Option : BillSpot.Buy), PacksShown && !View.Gifting ? Math.Max(0, View.PackOf(View.Rows[0])) : 0);
    public override object PadPage => View.Gifting ? given : bought;
    static readonly object bought = new(), given = new();
    public override bool Back() => CloseOver() || View.LeaveGift();
}
