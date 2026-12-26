using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The revival dialog for a finger, in place of uirevivaldialog: a card that leaves the field in view, with the grave beside the
/// title and the message, the coupon's line, and the ways back side by side at its foot. What there is and what a tap does is
/// <see cref="RevivalState"/>'s, as on a PC. It has no way to close: it stays for as long as the player is dead.
/// </summary>
public sealed class PhoneRevivalWindow : PhoneWindow
{
    public const int LayoutWidth = PhonePartySearchWindow.LayoutWidth;

    const string Tomb = "uirevivaldialog#revival_dialog/m_tomb@normal:all", DarkTomb = "uirevivaldialog#revival_dialog/m_tomb@dark:all";
    const string BoxOff = "component_v1#export_checkbox@up:all", BoxOn = "component_v1#export_checkbox@selected_up:all";
    /// <summary>The pictures it needs.</summary>
    public static readonly string[] Pictures = [Tomb, DarkTomb, BoxOff, BoxOn];

    sealed class Form(PhoneRevivalWindow w) : RevivalState
    {
        /// <summary>The scene places the card: it knows what else stands on the screen.</summary>
        public override void Place(double stageW, double stageH) { }
        public override bool PlacesItself => true;
        public override double Height => 0;
        protected override void Mark(Dirty what) => w.Renew();
        public void Revive(int button) => PressRevive(button);
        public void Coupon() => PressCoupon();
    }

    readonly Form form;
    public RevivalState State => form;
    readonly PhoneArea card;
    public PhoneArea Card => card;
    public Func<string, string> Translate = static k => k;

    public PhoneRevivalWindow(PhoneKit kit) : base(kit, dims: false)
    {
        form = new Form(this);
        card = AddArea("card", 0, 0);
        (card.Look, card.Hidden) = (PhoneLook.None, true);
    }

    protected override bool Framed => false;
    protected override PhoneRect Covers => card.Hidden ? default : card.Box;
    /// <summary>The dead have no other window to go back to.</summary>
    protected override void AskClose() { }

    public void Start() => Renew();
    public void Closed() => Rest();

    // ---- where it stands

    readonly List<PhoneRect> taken = new();
    int needed;
    PhoneRect room;
    bool unplaced = true;

    void Renew()
    {
        unplaced = true;
        MarkAll();
    }

    /// <summary>The screen's room for the card, and what stands in it: so many of <paramref name="taken"/> as <paramref name="needed"/>
    /// says are kept free before the others.</summary>
    public void Place(PhoneRect room, IReadOnlyList<PhoneRect> taken, int needed)
    {
        (this.room, this.needed) = (room, needed);
        this.taken.Clear();
        this.taken.AddRange(taken);
        Renew();
    }

    /// <summary>What a card of one width holds.</summary>
    sealed class Plan
    {
        public int Width, Height, TitleSize, TextTop, CouponTop, ButtonTop, LabelSize;
        public PhoneRect Tomb;
        public List<PhoneRun[]> Title;
        public readonly List<(PhoneRun[] Runs, int Y)> Lines = new();
        public readonly List<PhoneRun[]>[] Labels = [null, null];
    }

    /// <summary>How wide the card is against the screen: the narrowest that has its height.</summary>
    static readonly double[] Shares = [.42, .5, .6, .72, .86, 1];
    Plan plan;

    protected override void BeforeSettle() => Arrange();

    void Arrange()
    {
        if (!unplaced) return;
        unplaced = false;
        var before = Touched;
        plan = null;
        var box = default(PhoneRect);
        if (!room.Empty)
        {
            for (int keep = taken.Count; box.Empty; keep = needed)
            {
                foreach (double share in Shares)
                {
                    plan = PlanOf((int)Math.Round(room.W * share));
                    box = PhoneHouseRoom.Free(room, keep == taken.Count ? taken : taken.GetRange(0, keep), plan.Height, plan.Width, plan.Width, M.Gap);
                    if (!box.Empty) break;
                }
                if (keep <= needed) break;
            }
            if (box.Empty)      // over what stands there: the ways back are what a dead player needs
            {
                foreach (double share in Shares) if ((plan = PlanOf((int)Math.Round(room.W * share))).Height <= room.H) break;
                box = new PhoneRect(room.X + (room.W - plan.Width) / 2, room.Y + Math.Max(0, (room.H - plan.Height) / 2), plan.Width, plan.Height);
            }
        }
        card.Hidden = box.Empty;
        card.Box = box;
        if (Touched != before) TouchedChanged?.Invoke();
    }

    int Letters => M.Text(38);

    Plan PlanOf(int width)
    {
        var p = new Plan { Width = width, TitleSize = Math.Max(M.Big, Letters) };
        int edge = M.TextMargin + M.Rim, y = edge, high = M.S(190);
        string tomb = form.Dark ? DarkTomb : Tomb;
        double shape = Math.Max(Kit.Font.Shape(Tomb), Kit.Font.Shape(DarkTomb));
        int wide = (int)Math.Round(high * (shape > 0 ? shape : 1)), own = (int)Math.Round(high * (Kit.Font.Shape(tomb) is > 0 and var s ? s : 1));
        p.Tomb = new PhoneRect(edge + (wide - own) / 2, edge, own, high);
        int left = edge + wide + M.Gap + M.Rim, room = width - edge - left;
        string title = PhoneMarkup.Text(Translate(form.Dark ? RevivalState.DarkTitleKey : RevivalState.TitleKey));
        p.Title = Kit.Wrap([new PhoneRun(title, PhoneKit.Gold)], p.TitleSize, room);
        p.TextTop = y;
        y += p.Title.Count * PhoneKit.LinePitch(p.TitleSize) + M.Rim;
        int pitch = PhoneKit.LinePitch(Letters);
        foreach (var words in PhoneMarkup.Paragraphs(form.Message, PhoneKit.White))
        {
            if (words.Count == 0) { y += pitch / 2; continue; }
            foreach (var line in Kit.Wrap(words, Letters, room)) { p.Lines.Add((line, y)); y += pitch; }
        }
        y = Math.Max(y, p.Tomb.Bottom) + M.Gap;
        if (form.Paid) { p.CouponTop = y; y += M.Button + M.Gap; }
        p.ButtonTop = y;
        p.Height = y + M.Foot + edge;

        // both ways back in letters of one size, over two lines before smaller ones
        int buttons = form.Paid ? 2 : 1, text = (width - 2 * edge - (buttons - 1) * M.Gap) / buttons - 2 * M.TextMargin;
        for (int size = M.Big; ; size = Math.Max(M.Least, size - Math.Max(1, size / 16)))
        {
            bool fits = true;
            for (int b = 1; b <= buttons; b++)
            {
                var runs = PhoneMarkup.Paragraphs(form.LabelOf(b), PhoneKit.White);
                var lines = runs.Count == 0 ? new List<PhoneRun[]>() : Kit.Wrap(runs[0], size, text, signsHold: true);
                p.Labels[b - 1] = lines;
                fits &= lines.Count * PhoneKit.LinePitch(size) <= M.Foot - M.Gap && (lines.Count <= 2 || size <= M.Small);
            }
            p.LabelSize = size;
            if (fits || size <= M.Least) break;
        }
        return p;
    }

    // ---- what it shows

    protected override void Build(PhoneArea a)
    {
        a.Parts.Clear();
        if (a.Hidden || plan == null) return;
        int edge = M.TextMargin + M.Rim;
        a.Parts.Add(new PhonePart { Name = "window", Kind = PhoneKind.Panel, Look = PhoneLook.Clear, Box = a.Box });
        var tomb = new PhonePart { Name = "tomb", Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = plan.Tomb.Moved(a.Box.X, a.Box.Y) };
        tomb.Icons.Add(new PhoneIcon(form.Dark ? DarkTomb : Tomb, tomb.Box));
        a.Parts.Add(tomb);
        int left = a.Box.X + edge + (int)Math.Round(M.S(190) * Math.Max(Kit.Font.Shape(Tomb), Kit.Font.Shape(DarkTomb))) + M.Gap + M.Rim;
        int y = a.Box.Y + plan.TextTop, pitch = PhoneKit.LinePitch(plan.TitleSize), n = 0;
        foreach (var line in plan.Title) { a.Parts.Add(Kit.Line("title " + n++, line, plan.TitleSize, left, y, pitch)); y += pitch; }
        n = 0;
        foreach (var (runs, top) in plan.Lines) a.Parts.Add(Kit.Line("message " + n++, runs, Letters, left, a.Box.Y + top, PhoneKit.LinePitch(Letters)));

        int x = a.Box.X + edge, wide = a.Box.W - 2 * edge;
        if (form.Paid)
            a.Parts.Add(Kit.Button("coupon", new PhoneRect(x, a.Box.Y + plan.CouponTop, wide, M.Button), PhoneMarkup.Text(Translate(RevivalState.CouponKey)),
                form.Coupon, PhoneLook.Cell, form.CouponEnabled ? null : "", M.Big, form.CouponOn ? BoxOn : BoxOff, M.S(56)));
        int each = form.Paid ? (wide - M.Gap) / 2 : wide;
        a.Parts.Add(WayBack(1, "free", new PhoneRect(x, a.Box.Y + plan.ButtonTop, each, M.Foot), PhoneLook.Yellow));
        if (form.Paid) a.Parts.Add(WayBack(2, "paid", new PhoneRect(x + wide - each, a.Box.Y + plan.ButtonTop, each, M.Foot), PhoneLook.Grey));
    }

    /// <summary>A button with its price's sign inside the words. The price can change under the finger: then the tap does nothing.</summary>
    PhonePart WayBack(int button, string name, PhoneRect box, PhoneLook look)
    {
        var p = Kit.Button(name, box, "", () => form.Revive(button), look, form.Takes(button) ? null : "", plan.LabelSize);
        var lines = plan.Labels[button - 1];
        int size = plan.LabelSize, pitch = PhoneKit.LinePitch(size);
        int y = (int)Math.Round(box.Y + (box.H - (lines.Count - 1) * pitch) / 2.0) - pitch / 2;       // a line's letters stand at half its pitch
        uint ink = PhoneKit.InkOn(p.Look);
        foreach (var runs in lines)
        {
            var line = Kit.Line(name, runs, size, 0, y, pitch);
            double right = 0;
            foreach (var t in line.Texts) right = Math.Max(right, t.X + Kit.Width(t.Text, size));
            foreach (var i in line.Icons) right = Math.Max(right, i.Box.Right);
            int by = box.X + (int)Math.Round((box.W - right) / 2);
            foreach (var t in line.Texts) p.Texts.Add(t with { X = t.X + by, Color = ink });
            foreach (var i in line.Icons) p.Icons.Add(i with { Box = i.Box.Moved(by, 0) });
            y += pitch;
        }
        p.Label = PhoneMarkup.Text(form.LabelOf(button));
        p.LabelSize = size;
        p.Key = form.LabelOf(button) + (form.CouponOn ? " coupon" : "");
        return p;
    }
}
