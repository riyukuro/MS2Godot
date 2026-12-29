using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The buttons of the bar in the order they stand in it.</summary>
public enum TopButton { TokenPocket, MaidStatus, FishingBook, PcBang, PcBangCn1, PcBangCn2, KeyboardGuide, KeyboardMode, MouseMode, GamePadOn, GamePadOff, Search }

/// <summary>One button of the bar as it stands; it is itself what the mouse hits.</summary>
public sealed class UpperHudButton
{
    public TopButton Kind { get; internal init; }
    public bool Shown { get; internal set; }
    /// <summary>One that is off shows it and lets the mouse through.</summary>
    public bool Enabled { get; internal set; } = true;
    public bool Over { get; internal set; }
    public bool Down { get; internal set; }
    /// <summary>The number on its corner, 0 for none.</summary>
    public int Badge { get; internal set; }
    public double X { get; internal set; }
    public double Y { get; internal set; }

    /// <summary>0 as it stands, 1 under the mouse, 2 pressed, 3 off.</summary>
    public int State => !Enabled ? 3 : Down ? 2 : Over ? 1 : 0;

    /// <summary>What its tooltip says, a key of the interface's text table.</summary>
    public string Says { get; internal init; }
}

/// <summary>What of the bar is to be drawn again.</summary>
[Flags]
public enum UpperHudMarks
{
    None = 0,
    /// <summary>The texts, the buttons' places and all that stands behind them.</summary>
    Row = 1,
    Buttons = 2,
    /// <summary>The notice says something else, or came or went.</summary>
    Notice = 4,
    /// <summary>The notice moved on.</summary>
    NoticeAt = 8,
    /// <summary>A frame of the lights, or of the sign of a running search.</summary>
    Frames = 16,
    All = -1,
}

/// <summary>
/// The bar at the top of the screen without its movie (ours): <see cref="UpperHudController"/> says what it shows, a canvas draws
/// it. The clock, the two amounts and the buttons stand in a row, each as far from the one before as the movie sets it; a button
/// that is not there leaves no gap. For a finger the buttons are larger, and stand below the amounts when the row gets longer than
/// <see cref="Widest"/>. Fields that are on no stage measure the texts in the size their letters are drawn in.
/// </summary>
public sealed class NativeUpperHud : NativeHudPart
{
    /// <summary>The size the movie reports, by which its place is found.</summary>
    public const double AreaW = 1055, AreaH = 112.6;
    /// <summary>The ground's height, and how far it goes on behind the last button.</summary>
    public const double GroundH = 45, GroundMore = 68;
    public const double Button = 28, FingerButton = 62;
    public const double TextY = 7, TextH = 23, ClockX = 6, TimeX = 32;
    /// <summary>Where the number of an amount begins, behind its sign.</summary>
    public const double MesoText = 24, MeratText = 26;
    /// <summary>The notice's line below the row: its ground, and the part of it the text is seen in.</summary>
    public const double NoticeY = 32, NoticeW = 500, NoticeH = 28;
    /// <summary>The sign of a running dungeon search.</summary>
    public const double SearchX = 1, SearchY = 64, SearchW = 212, SearchH = 34;
    /// <summary>The most it takes on a phone: two rows, the notice's line and the sign of a search, or three rows.</summary>
    public const double Tallest = 2 * FingerButton + SearchY + SearchH - NoticeY;
    public const double HotX = -17, HotY = -11;
    /// <summary>The lights of a gain start this far before what was gained.</summary>
    public const double GainBefore = 55, GainY = -9;
    public const int GainFrames = 31, SearchFrames = 80;
    const double Step32 = 32, Gap = 10, ButtonY = 2, FieldMore = 4, Leading = 2;

    sealed class Spot { }
    static readonly object MeratSpot = new Spot(), HotSpot = new Spot(), NoticeSpot = new Spot(), GroundSpot = new Spot();

    readonly Func<uint> now;
    readonly Action<TopButton> pressed;
    readonly Action noticePressed;
    readonly Func<string, AsTooltip> tooltips;
    readonly TextRuler time, meso, merat, notice, version;
    readonly UpperHudButton[] buttons;
    NoticeClock clock;
    double meratW;
    object hover, held, let;

    public IReadOnlyList<UpperHudButton> Buttons => buttons;

    public string Time { get; private set; } = "";
    public string Meso { get; private set; } = "";
    public string Merat { get; private set; } = "";
    public bool HasMerat { get; private set; } = true;
    public string Version { get; private set; } = "version";
    public bool HasVersion { get; private set; }
    public bool HotTime { get; private set; }
    public bool Searching { get; private set; }
    /// <summary>The frame of the sign of a running search; it stands still while there is none.</summary>
    public int SearchFrame { get; private set; }
    /// <summary>The frames of the lights of a gain, -1 for none.</summary>
    public int MeratGain { get; private set; } = -1;
    public int TokenGain { get; private set; } = -1;

    /// <summary>The run of the notice as it is written (its text several times), "" for none, and where it begins on its line.</summary>
    public string NoticeRun { get; private set; } = "";
    public int NoticeX { get; private set; }

    public double MesoX { get; private set; }
    public double MeratX { get; private set; }
    /// <summary>Where the row ends.</summary>
    public double End { get; private set; }
    /// <summary>Where the version's text begins: behind the row, or behind the amounts when the buttons stand below them.</summary>
    public double VersionX { get; private set; }
    /// <summary>The row it stands in: that of the amounts, or the last one where only that has the room.</summary>
    public double VersionY { get; private set; }
    public double GroundW { get; private set; }
    /// <summary>From where on nothing more stands in the row: behind its last button, or behind the version's text.</summary>
    public double FreeX { get; private set; }
    /// <summary>The height of the row's ground: two rows when the buttons have their own, three when they need two.</summary>
    public double RowsH { get; private set; } = GroundH;
    /// <summary>How far the clock and the amounts stand below their place in the movie.</summary>
    public double TextDown => finger ? (FingerButton - GroundH) / 2 + 3 : 0;
    /// <summary>The same for what stands below the row.</summary>
    public double Lower => finger ? RowsH - NoticeY : 0;

    /// <summary>What the bar takes with all that is shown below it.</summary>
    public RectD Room => new(0, 0, GroundW, Searching ? SearchY + SearchH + Lower : NoticeRun.Length > 0 ? NoticeY + NoticeH + Lower : RowsH);
    /// <summary>The line of the running notice, shorter than the row above it.</summary>
    public RectD NoticePlace => new(0, NoticeY + Lower, NoticeLength, NoticeH);
    /// <summary>How long that line is: on a phone no longer than the room there is for the row.</summary>
    public double NoticeLength => finger ? Math.Min(NoticeW, widest) : NoticeW;

    /// <summary>The buttons are for a finger.</summary>
    public bool Finger
    {
        get => finger;
        set { if (finger != value) { finger = value; Arrange(); } }
    }
    bool finger;

    /// <summary>The length of the row for a finger from which the buttons go below the amounts.</summary>
    public double Widest
    {
        get => widest;
        set { if (widest != value) { widest = value; if (finger) Arrange(); } }
    }
    double widest = double.MaxValue;

    protected override int TooltipId => -28;

    internal NativeUpperHud(UiHost host, AsDisplayObject clip, Func<uint> now, Action<TopButton> pressed, Action noticePressed,
        Func<string, AsTooltip> tooltips) : base(host, clip)
    {
        (this.now, clock, this.pressed, this.noticePressed, this.tooltips) = (now, new(now()), pressed, noticePressed, tooltips);
        (time, meso, merat, notice, version) = (Ruler(), Ruler(), Ruler(), Ruler(), Ruler());
        const string Tip = "$s_upper_hud_tooltip_";
        buttons =
        [
            new() { Kind = TopButton.TokenPocket, Shown = true },
            new() { Kind = TopButton.MaidStatus, Shown = true, Says = Tip + "manufacture" },
            new() { Kind = TopButton.FishingBook, Shown = true, Says = Tip + "fishingbook" },
            new() { Kind = TopButton.PcBang, Says = Tip + "pcbang" },
            new() { Kind = TopButton.PcBangCn1, Says = Tip + "pcbang" },
            new() { Kind = TopButton.PcBangCn2, Says = Tip + "pcbang" },
            new() { Kind = TopButton.KeyboardGuide, Shown = true, Says = Tip + "keyboard_guide" },
            new() { Kind = TopButton.KeyboardMode, Says = Tip + "keyboard_mouse" },
            new() { Kind = TopButton.MouseMode, Says = Tip + "keyboard_mouse" },
            new() { Kind = TopButton.GamePadOn, Says = Tip + "gamepad_on" },
            new() { Kind = TopButton.GamePadOff, Says = Tip + "gamepad_off" },
            new() { Kind = TopButton.Search, Shown = true, Says = "$s_gamedictionary_tooltip_search" },
        ];
        Listen("mouseDown", () =>
        {
            held = UnderMouse();
            // a press takes the tooltip away; a finger's tap on the money is what asks for it
            if (!finger || held is UpperHudButton) QuietTip(held);
            Looks();
        });
        host.Player.Stage.addEventListener("mouseUp", new AsPlainFunction(host.RT, new NativeMethod("bar let go", (_, _) =>
        {
            (let, held) = (held, null);
            Looks();
            return Rt.Undef;
        })));
        Arrange();

        TextRuler Ruler() => new(host, new RectD(0, 0, 200, 27), 16, Leading);
    }

    public static NativePartHost NewHost(UpperHudController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(new RectD(0, 0, AreaW, AreaH));
        return host;
    }

    public UpperHudButton this[TopButton kind] => buttons[(int)kind];

    // what the controller says

    internal void Says(TopButton kind, bool shown)
    {
        var b = this[kind];
        if (b.Shown == shown) return;
        b.Shown = shown;
        Arrange();
    }

    internal void Allows(TopButton kind, bool enabled)
    {
        var b = this[kind];
        if (b.Enabled == enabled) return;
        b.Enabled = enabled;
        Mark(UpperHudMarks.Buttons);
        HitsChanged();
    }

    /// <summary>Whether the PC bang's button has a badge: the GMS2 files' has none. Said by who draws it.</summary>
    public bool PcBangCounts { get; set; } = true;

    /// <summary>The number on a button, 0 for none.</summary>
    public int BadgeOf(UpperHudButton b) => b.Kind == TopButton.PcBang && !PcBangCounts ? 0 : b.Badge;

    internal void Counts(TopButton kind, int badge)
    {
        var b = this[kind];
        if (b.Badge == badge) return;
        b.Badge = badge;
        Mark(UpperHudMarks.Buttons);
    }

    internal void SetTime(string text) { if (Time != text) { Time = text; Arrange(); } }

    internal void SetMoney(string meso, string merat)
    {
        if (Meso == meso && Merat == merat) return;
        (Meso, Merat) = (meso, merat);
        Arrange();
        if (MeratSpot == hover) TipAgain();
    }

    internal void SetHasMerat(bool has) { if (HasMerat != has) { HasMerat = has; Arrange(); } }

    internal void SetVersion(bool shown, string text)
    {
        if (HasVersion == shown && Version == text) return;
        (HasVersion, Version) = (shown, text);
        if (finger) Arrange(); else { MeasureFree(); Mark(UpperHudMarks.Row); }
    }

    void MeasureFree() => FreeX = HasVersion ? Math.Max(End, VersionX + version.WidthOf(Version) + FieldMore) : End;

    internal void SetHotTime(bool on)
    {
        if (HotTime == on) return;
        HotTime = on;
        Mark(UpperHudMarks.Row);
        HitsChanged();
    }

    internal void SetSearching(bool on)
    {
        if (Searching == on) return;
        Begin();
        Searching = on;
        Mark(UpperHudMarks.Row);
        HitsChanged();
    }

    /// <summary>The lights of a gain begin anew: of tokens, or of merats.</summary>
    internal void Gained(bool token)
    {
        Begin();
        if (token) TokenGain = 0; else MeratGain = 0;
        Mark(UpperHudMarks.Frames);
    }

    /// <summary>How wide a notice is in the letters it is drawn in.</summary>
    internal double WidthOfNotice(string html) => notice.WidthOf(html);

    internal void SetNotice(string run)
    {
        if (NoticeRun == run) return;
        bool came = NoticeRun.Length == 0 || run.Length == 0;
        NoticeRun = run;
        Mark(UpperHudMarks.Notice);
        if (came) HitsChanged();
    }

    internal void SetNoticeX(int x)
    {
        if (NoticeX == x) return;
        NoticeX = x;
        Mark(UpperHudMarks.NoticeAt);
    }

    /// <summary>The sizes the canvas draws the letters in; true when the notice's is another one (its run is to be measured anew).</summary>
    public bool Letters(double timeSize, double mesoSize, double meratSize, double noticeSize, double versionSize)
    {
        if (time.Letters(timeSize) | meso.Letters(mesoSize) | merat.Letters(meratSize) | version.Letters(versionSize)) Arrange();
        return notice.Letters(noticeSize);
    }

    /// <summary>The size the clock's letters are drawn in: larger with the text size option, on a phone too.</summary>
    public double LetterSize => time.Size;

    void Arrange()
    {
        double x = TimeX + time.WidthOfPlain(Time) + FieldMore + Gap;
        MesoX = x;
        x += MesoText + meso.WidthOfPlain(Meso) + FieldMore + Gap;
        if (HasMerat)
        {
            MeratX = x;
            meratW = MeratText + merat.WidthOfPlain(Merat) + FieldMore;
            x += meratW + Gap;
        }
        double step = finger ? FingerButton : Step32, y = finger ? 0 : ButtonY, amounts = x, more = 0, end = 0;
        if (finger)
        {
            if (HasVersion) more = version.WidthOf(Version) + FieldMore + Gap;
            int shown = 0;
            foreach (var b in buttons) if (b.Shown) shown++;
            if (x + shown * step + more > widest) (x, y) = (0, FingerButton);
        }
        foreach (var b in buttons)
        {
            if (!b.Shown) continue;
            // on a small phone not even the buttons alone have room side by side
            if (finger && y > 0 && x > 0 && x + step > widest) (x, y) = (0, y + FingerButton);
            (b.X, b.Y) = (x, y);
            x += step;
            end = Math.Max(end, x);
        }
        End = finger ? end : x - Step32 + 30;
        (VersionX, VersionY) = finger && y > 0 ? (amounts, 0) : (End, 0);
        // the last row has more room when the buttons take two
        if (finger && y > 0 && amounts + more > widest && x + more <= widest) (VersionX, VersionY) = (x, y);
        GroundW = finger ? Math.Max(End, VersionX + more) : End + GroundMore;
        RowsH = finger ? y + FingerButton : GroundH;
        MeasureFree();
        Mark(UpperHudMarks.Row | UpperHudMarks.Buttons | (finger ? UpperHudMarks.Notice : 0));
        HitsChanged();
    }

    // marks

    UpperHudMarks marks = UpperHudMarks.All;
    void Mark(UpperHudMarks m) { marks |= m; Mark(); }
    public override void MarkAll() => Mark(UpperHudMarks.All);
    public UpperHudMarks TakeMarks() { var was = marks; marks = 0; Drawn(); return was; }

    // time

    bool Still => MeratGain < 0 && TokenGain < 0 && !Searching;

    /// <summary>The first thing that moves begins with a whole frame. At rest nothing asks for the time.</summary>
    void Begin() { if (Still) clock.Rest(now()); }

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (Still) return;
        for (int n = clock.Frames(now()); n > 0; n--) Turn();
    }

    internal void Turn()
    {
        if (Still) return;
        if (MeratGain >= 0 && ++MeratGain >= GainFrames) MeratGain = -1;
        if (TokenGain >= 0 && ++TokenGain >= GainFrames) TokenGain = -1;
        if (Searching) SearchFrame = (SearchFrame + 1) % SearchFrames;
        Mark(UpperHudMarks.Frames);
    }

    // the mouse

    protected override void HoverChanged(object hit) { hover = hit; Looks(); }

    void Looks()
    {
        foreach (var b in buttons)
        {
            bool over = b == hover, down = over && b == held;
            if (b.Over == over && b.Down == down) continue;
            (b.Over, b.Down) = (over, down);
            Mark(UpperHudMarks.Buttons);
        }
    }

    // pressed and let go on the same one
    protected override void Clicked(object hit)
    {
        bool same = hit == let;
        let = null;
        if (same) Press(hit);
    }

    public override void Press(object hit)
    {
        if (hit == NoticeSpot) { if (NoticeRun.Length > 0) noticePressed(); return; }
        if (hit is not UpperHudButton { Shown: true, Enabled: true } b) return;
        QuietTip(b);
        pressed(b.Kind);
    }

    // side by side and never over each other: two that overlap leave a hole there
    protected override void AddHits(AsGraphics g)
    {
        g.drawRect(0, 0, GroundW, RowsH);
        if (HotTime)
        {
            var at = PlaceOf(HotSpot);
            double top = Math.Max(at.Y, 0);
            if (at.Y < 0) g.drawRect(at.X, at.Y, at.W, -at.Y);
            g.drawRect(at.X, top, -at.X, at.Y + at.H - top);
        }
        if (NoticeRun.Length > 0)
        {
            var at = PlaceOf(NoticeSpot);
            double top = Math.Max(at.Y, RowsH);
            g.drawRect(at.X, top, at.W, at.Y + at.H - top);
        }
        if (Searching) g.drawRect(SearchPlace.X, SearchPlace.Y, SearchPlace.W, SearchPlace.H);
    }

    RectD SearchPlace => new(SearchX, SearchY + Lower, SearchW, SearchH);

    /// <summary>The bar takes the mouse on all of its ground, as the movie's does: a click there never goes into the field.</summary>
    public override object At(double x, double y)
    {
        if (HotTime && Has(PlaceOf(HotSpot))) return HotSpot;
        foreach (var b in buttons) if (b.Shown && b.Enabled && Has(PlaceOf(b))) return b;
        if (HasMerat && Has(PlaceOf(MeratSpot))) return MeratSpot;
        if (NoticeRun.Length > 0 && Has(PlaceOf(NoticeSpot))) return NoticeSpot;
        return Has(PlaceOf(GroundSpot)) || Searching && Has(SearchPlace) ? GroundSpot : null;
        bool Has(RectD at) => x >= at.X && x < at.X + at.W && y >= at.Y && y < at.Y + at.H;
    }

    public override RectD PlaceOf(object hit)
    {
        if (hit is UpperHudButton b) return finger ? new(b.X, b.Y, FingerButton, FingerButton) : new(b.X, b.Y, Button, Button);
        if (hit == MeratSpot) return new(MeratX, finger ? 0 : TextY, meratW, finger ? FingerButton : TextH);
        if (hit == HotSpot) return new(HotX + HotIn, HotY + TextDown, HotW, HotH);
        if (hit == NoticeSpot) return NoticePlace;
        return new(0, 0, GroundW, RowsH);
    }

    /// <summary>The sparks round the clock, which take the mouse and stand a little inside their clip.</summary>
    public const double HotIn = 5.5, HotW = 106.5, HotH = 56.1;

    // the maid's and the PC bang's button count their badge in; the sparks' tooltip goes by their clip's place
    protected override RectD TooltipPlaceOf(object hit)
    {
        var at = PlaceOf(hit);
        if (!finger && hit is UpperHudButton b)
            at = at with { W = b.Kind switch { TopButton.MaidStatus => 33, TopButton.PcBang when PcBangCounts => 29, _ => at.W } };
        return hit == HotSpot ? at with { X = HotX } : at;
    }

    public override AsTooltip TooltipOf(object hit)
    {
        if (hit == MeratSpot) return tooltips("m_marat");
        if (hit == HotSpot) return tooltips("m_effectHotTime");
        if (hit is not UpperHudButton b) return null;
        if (b.Kind == TopButton.TokenPocket) return tooltips("m_tokenPocketButton");
        var tip = new AsTooltip();
        tip["tooltip"] = "export_common_tooltip_tooltipText";
        (tip["onDelay"], tip["offDelay"]) = (300, 60000);
        tip.SetTooltipAlign(7);
        (tip["offsetX"], tip["offsetY"]) = (b.Kind is TopButton.KeyboardMode or TopButton.MouseMode ? 2 : 5, 22);
        tip["text"] = b.Kind == TopButton.Search ? Host.Player.Translate?.Invoke(b.Says) ?? b.Says : b.Says;
        return tip;
    }
}
