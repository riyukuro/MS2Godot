using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>What the buttons of a damage meter do.</summary>
public enum MeterButton { Notice, Mode, Reset, Close }

/// <summary>
/// The damage meters drawn by the engine (ours): the ranking of a party (the party's meter and the chaos meter), or the player's own
/// value alone. Places and times are measured on the running movies. The controller writes its values every 100 ms; what reads the
/// same is not drawn again, and a change makes nothing. A ranking shows its title, its buttons and the time while the mouse is over
/// it. A row whose member changed lets the next one slide up; its bar is as long as the member's share of the largest value.
/// On a phone there is no mouse over it: it shows the first rows and the player's own, and a tap opens it with everything else and
/// buttons as large as a finger.
/// </summary>
public sealed class NativeDamageMeter : NativeDockPart
{
    public const double Width = 298, RowX = 9, RowWidth = 280, RowHigh = 22, RowStep = 25, ButtonWide = 22, ButtonHigh = 23;
    /// <summary>The place of the first row, the space over the player's own row and its line, and where the plate starts while the mouse
    /// is elsewhere.</summary>
    public const double FirstRow = 58, OwnGap = 10, Folded = 50;
    const double TitleY = 9, OwnFirst = 93, LineX = 5;
    /// <summary>Where the meters stand first, and how much of one stays on the screen while the mouse moves it: the movie holds its corner.</summary>
    const double StartX = 4, StartY = 400, KeptX = 1, KeptY = 19;
    /// <summary>The meter of the player's own value: how high it is and where its row stands.</summary>
    const double SingleHigh = 90, SingleRow = 56;
    /// <summary>The frames a row needs to slide up.</summary>
    public const int SlideFrames = 29;
    /// <summary>The top row's light begins here and ends with the clip.</summary>
    public const int LightFrom = 10, LightEnd = 70;
    const double FrameMs = 1000.0 / 60;
    /// <summary>On a phone: the rows of the closed meter, how high a button is, the room between them and round their row.</summary>
    const int FewRows = 3;
    public const double FingerHigh = 58;
    /// <summary>A unit of the meter on a phone, in millimetres: its text can be read and its buttons are 7 mm high.</summary>
    public const float UnitMm = .122f;
    const double FingerGap = 4;

    [Flags]
    public enum Marks { None = 0, Plate = 1, Title = 2, Time = 4, Rows = 8, Buttons = 16, All = 31 }

    [Flags]
    public enum FaceMarks { None = 0, Bar = 1, Value = 2, Who = 4, All = 7 }

    /// <summary>A member as a row shows it.</summary>
    public sealed class Face
    {
        public long Id { get; private set; }
        public int Rank { get; private set; }
        public int Level { get; private set; }
        public int Job { get; private set; }
        public string Name { get; private set; } = "";
        public LiveText Value { get; } = new(28);
        /// <summary>How much of the bar is filled, 0 to 1.</summary>
        public double Share { get; private set; } = 1;
        /// <summary>The width of the fill: it grows in hundredths of the most, and has all of the row with 99 of them.</summary>
        public double Filled => FilledOf(Share);
        public FaceMarks Marked { get; private set; } = FaceMarks.All;

        internal bool Set(long id, int rank, int level, int job, string name, double share, ReadOnlySpan<char> value)
        {
            var now = FaceMarks.None;
            if (Value.Set(value)) now |= FaceMarks.Value;
            if (FilledOf(share) != FilledOf(Share)) now |= FaceMarks.Bar;
            if (id != Id || rank != Rank || level != Level || job != Job || name != Name) now |= FaceMarks.Who;
            (Id, Rank, Level, Job, Name, Share) = (id, rank, level, job, name, share);
            Marked |= now;
            return now != FaceMarks.None;
        }

        static double FilledOf(double share) => RowWidth * Math.Clamp(Math.Ceiling(share * 100 - 1e-6) / 99, 0, 1);

        internal void MarkAll() => Marked = FaceMarks.All;
        public FaceMarks TakeMarks() { var m = Marked; Marked = FaceMarks.None; return m; }
    }

    /// <summary>A place in the ranking: who is there, and who comes while the row slides.</summary>
    public sealed class Row
    {
        public double Y { get; internal init; }
        public Face Now { get; internal set; } = new();
        public Face Next { get; internal set; } = new();
        /// <summary>The frame of the slide, 0 at rest.</summary>
        public int Frame { get; internal set; }
        public bool Shown { get; internal set; }
        public bool Slides => Frame > 0 && Frame < SlideFrames;
        /// <summary>Who the place belongs to.</summary>
        internal Face Of => Slides ? Next : Now;
    }

    public sealed record Button(MeterButton Is, double X, double Y);

    readonly object body = new();
    readonly Row[] rows = new Row[PartyDpsController.ShownRows];
    readonly Button[] buttons;
    double left;
    bool open, touch;
    int room = PartyDpsController.ShownRows;

    /// <summary>The meter shows one value: the player's own.</summary>
    public bool Single { get; }
    public IReadOnlyList<Row> Rows => rows;
    public IReadOnlyList<Button> Buttons => buttons;
    /// <summary>How many rows of the ranking show.</summary>
    public int Count { get; private set; }
    /// <summary>The player's own row under the ranking.</summary>
    public Face Own { get; } = new();
    public bool OwnShown { get; private set; }
    public string Title { get; private set; } = "";
    public LiveText Time { get; } = new(16);
    public Marks Marked { get; private set; } = Marks.All;
    /// <summary>The title, the buttons and the time show.</summary>
    public bool Open => Single && !touch || open;
    /// <summary>The title shows; the player's own meter always has it.</summary>
    public bool Titled => Single || open;

    /// <summary>The form for fingers: a tap on the meter opens and closes it.</summary>
    public bool Touch
    {
        get => touch;
        set
        {
            if (touch == value) return;
            (touch, open) = (value, false);
            Rearranged();
        }
    }

    /// <summary>The meter opened, closed or got another number of rows: whoever gives it a place measures it again.</summary>
    public Action Resized;

    /// <summary>The player opened the meter on a phone, which has room for one opened meter.</summary>
    public Action Opened;

    public void Fold()
    {
        if (!touch || !open) return;
        open = false;
        Rearranged();
    }

    void Rearranged()
    {
        MarkAll();
        HitsChanged();
        Resized?.Invoke();
    }

    /// <summary>The rows that show: all, or as many as a phone has room for.</summary>
    public int Listed => !touch ? Count : Math.Min(Count, open ? room : FewRows);

    /// <summary>How high the meter is on a phone when it is closed or opened with all its rows.</summary>
    public double FoldedHigh => Single ? SingleHigh : PlateFolded(Math.Max(1, Math.Min(Count, FewRows)));
    public double OpenHigh => HighOpen(Math.Max(1, Count));
    /// <summary>What it needs at least: the closed form's height, or the opened one's with a few of its rows.</summary>
    public double OneRowHigh => open ? HighOpen(1) : FoldedHigh;
    public double LeastHigh => open ? HighOpen(Math.Max(1, Math.Min(Count, FewRows))) : FoldedHigh;
    double HighOpen(int lines) => ButtonsY(lines) + FingerHigh + FingerGap + 2;
    double ButtonsY(int lines) => OwnRow(lines) + RowHigh + FingerGap;

    /// <summary>The opened meter has this height: it shows the rows that fit.</summary>
    public void Fit(double high)
    {
        int fits = Single ? room : Math.Clamp((int)((high - HighOpen(0)) / RowStep + 1e-6), 1, rows.Length);
        if (fits == room) return;
        bool shows = open && touch && Math.Min(Count, fits) != Math.Min(Count, room);
        room = fits;
        if (!shows) return;
        MarkAll();
        HitsChanged();
    }

    protected override int TooltipId => Single ? -31 : -30;

    /// <summary>The meter without its movie: an empty clip where the movie has its own.</summary>
    public static NativePartHost NewHost(UiController c, bool single)
    {
        var host = new NativePartHost(c, 1920, 1080);
        host.SetArea(new RectD(0, 0, Width, single ? SingleHigh : HighOf(1)));
        (host.Entity.x, host.Entity.y) = (StartX, StartY);
        return host;
    }

    public NativeDamageMeter(UiHost host, bool single) : base(host)
    {
        Single = single;
        for (int i = 0; i < rows.Length; i++) rows[i] = new Row { Y = FirstRow + i * RowStep };
        buttons = single
            ? new[] { new Button(MeterButton.Mode, 218.5, 8), new Button(MeterButton.Reset, 242.5, 8), new Button(MeterButton.Close, 267, 8) }
            : new[] { new Button(MeterButton.Notice, 195, 8), new Button(MeterButton.Mode, 218, 8), new Button(MeterButton.Reset, 241, 8), new Button(MeterButton.Close, 268, 8) };
        HitsChanged();
    }

    // ---- places

    int Lines => Math.Max(1, Listed);
    static double HighOf(int rows) => 168 + RowStep * rows;
    static double PlateFolded(int rows) => rows == 1 ? RowStep * 3 : Folded + RowStep * rows;
    /// <summary>The plate behind the rows.</summary>
    public RectD Plate => touch && open ? new(0, 0, Width, HighOpen(Lines)) : Single ? new(0, 0, Width, SingleHigh) : open ? new(0, 0, Width, HighOf(Lines))
        : new(0, Folded, Width, PlateFolded(Lines));
    public double OwnY => OwnRow(Lines);
    double OwnRow(int lines) => Single ? SingleRow : OwnFirst + RowStep * (lines - 1);
    /// <summary>The line over the player's own row. With a single member the movies leave it across the first row while the mouse is
    /// elsewhere (or is there, in the chaos meter); it stays between the rows here.</summary>
    public (double X, double Y) Line => (LineX, OwnY - OwnGap);
    /// <summary>The time and the hint under it.</summary>
    public double TimeY => touch ? TitleY : OwnY + RowStep;

    // ---- what the controller writes

    void Mark(Marks what) { Marked |= what; Mark(); }
    public Marks TakeMarks() { var m = Marked; Marked = Marks.None; return m; }

    public override void MarkAll()
    {
        foreach (var r in rows) { r.Now.MarkAll(); r.Next.MarkAll(); }
        Own.MarkAll();
        Mark(Marks.All);
    }

    public void SetTitle(string title)
    {
        if (title == Title) return;
        Title = title;
        Mark(Marks.Title);
    }

    public void SetTime(uint ms)
    {
        if (Time.SetClock(ms) && Titled) Mark(Marks.Time);
    }

    /// <summary>How many members the ranking lists.</summary>
    public void SetCount(int count)
    {
        count = Math.Clamp(count, 0, rows.Length);
        if (count == Count) return;
        for (int i = count; i < Count; i++) (rows[i].Shown, rows[i].Frame) = (false, 0);
        Count = count;
        Mark(Marks.Plate | Marks.Rows | Marks.Time);
        HitsChanged();
        if (touch) Resized?.Invoke();
    }

    /// <summary>The member at a place of the ranking; another one than before slides in.</summary>
    public void Set(int place, long id, int level, int job, string name, double share, ReadOnlySpan<char> value)
    {
        var r = rows[place];
        if (r.Shown && r.Of.Id != id)
        {
            if (r.Slides) (r.Now, r.Next) = (r.Next, r.Now);
            r.Next.Set(id, place + 1, level, job, name, share, value);
            r.Next.MarkAll();
            r.Frame = 1;
            Mark(Marks.Rows);
            return;
        }
        bool first = !r.Shown;
        r.Shown = true;
        if (r.Of.Set(id, place + 1, level, job, name, share, value) || first) Mark(Marks.Rows);
    }

    public void SetOwn(long id, int rank, int level, int job, string name, double share, ReadOnlySpan<char> value)
    {
        bool first = !OwnShown;
        OwnShown = true;
        if (Own.Set(id, rank, level, job, name, share, value) || first) Mark(Marks.Rows);
    }

    // ---- time

    public bool Moving
    {
        get { for (int i = 0; i < Count; i++) if (rows[i].Frame > 0) return true; return false; }
    }

    /// <summary>Time passes: the rows that slide go on, and the light on the first one after it.</summary>
    public void Step(double ms)
    {
        if (!Moving) { left = 0; return; }
        left += ms;
        int frames = (int)(left / FrameMs + 1e-6);
        if (frames <= 0) return;
        left = Math.Max(0, left - frames * FrameMs);
        for (int i = 0; i < Count; i++)
        {
            var r = rows[i];
            if (r.Frame == 0) continue;
            bool slid = r.Slides;
            r.Frame += frames;
            if (slid && !r.Slides) (r.Now, r.Next) = (r.Next, r.Now);
            if (r.Frame >= (i == 0 ? LightEnd : SlideFrames)) r.Frame = 0;
        }
        Mark(Marks.Rows);
    }

    // ---- the mouse

    protected override void AddHits(AsGraphics g)
    {
        var p = Plate;
        g.drawRect(p.X, p.Y, p.W, p.H);
    }

    public override object At(double x, double y)
    {
        if (Open)
            foreach (var b in buttons)
            {
                var r = PlaceOf(b);
                if (x >= r.X && x < r.X + r.W && y >= r.Y && y < r.Y + r.H) return b;
            }
        var p = Plate;
        return x >= p.X && x < p.X + p.W && y >= p.Y && y < p.Y + p.H ? body : null;
    }

    public override RectD PlaceOf(object hit)
    {
        if (hit is not Button b) return Plate;
        if (!touch) return new(b.X, b.Y, ButtonWide, ButtonHigh);
        double wide = (RowWidth + FingerGap) / buttons.Length;
        return new(RowX + Array.IndexOf(buttons, b) * wide, ButtonsY(Lines), wide - FingerGap, FingerHigh);
    }
    public override AsTooltip TooltipOf(object hit) => null;

    protected override bool Drags(object hit) => !touch && ReferenceEquals(hit, body);

    protected override (double X, double Y) DragTo(double x, double y)
    {
        var stage = Host.Player.Stage;
        return (Math.Clamp(x, 0, Math.Max(0, stage.stageWidth - KeptX)), Math.Clamp(y, 0, Math.Max(0, stage.stageHeight - KeptY)));
    }

    protected override void LooksChanged(object hit)
    {
        if (hit is Button) Mark(Marks.Buttons);
        bool now = Hover != null || Held != null;
        if (now == open || Single || touch) return;
        open = now;
        Mark(Marks.Plate | Marks.Title | Marks.Time | Marks.Buttons);
        HitsChanged();
    }

    protected override void WentDown(object hit)
    {
        if (hit is Button) UiSound.Play(UiSound.ButtonClick);
    }

    public override void Press(object hit)
    {
        if (hit is not Button b)
        {
            if (!touch) return;
            open = !open;
            if (open) Opened?.Invoke();
            Rearranged();
            return;
        }
        Tell(b.Is switch { MeterButton.Notice => "onNotice", MeterButton.Mode => "onTextToggle", MeterButton.Reset => "onReset", _ => "OnCloseDialog" });
    }
}
