using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The whisper, gift and boss notes without their movie (ours): <see cref="WhisperNotifyController"/> adds them, a canvas draws them.
/// The newest stands on top; the oldest falls out at the bottom, the others with it, when the time after the last note is over or when
/// there are too many. Measured on the running movie, frame by frame.
/// </summary>
public sealed class NativeWhisperNotify : NativeHudPart
{
    public enum Kind { Whisper, System, Gift }

    /// <summary>A note. Its sizes are those it has at rest.</summary>
    public sealed class Row
    {
        public Kind Kind { get; init; }
        public string Key { get; init; }
        /// <summary>The words, html.</summary>
        public string Text { get; init; }
        public string Picture { get; internal set; } = "";
        /// <summary>What the slot of a gift shows.</summary>
        public BagSlotLook Look { get; init; }
        /// <summary>The frames it has played, up to the last one that changes something.</summary>
        public int Frame { get; internal set; }
        public double FieldW { get; internal set; }
        public double FieldH { get; internal set; }
        internal double TextW, TextH;
        public double BalloonW { get; internal set; }
        public double BalloonH { get; internal set; }
        public double Height => BalloonH;
        public double Width => Kind == Kind.Whisper ? WhisperX + BalloonW : BalloonW;
        public double X { get; internal set; }
        public double Y { get; internal set; }
        public double Scale { get; internal set; } = 1;
        public double Alpha { get; internal set; } = 1;
        /// <summary>Counts what changes the picture of the note itself, not its place.</summary>
        public int Version { get; internal set; }
    }

    /// <summary>The movie is empty when it is placed, so its upper edge stands at the place's middle.</summary>
    static readonly RectD Bounds = default;
    /// <summary>Where the balloon of a whisper stands once it slid out from behind the picture.</summary>
    public const double WhisperX = 48;
    /// <summary>The widest a text's field gets, its height, and the balloon's least height.</summary>
    public const double WidestField = 369, LeastField = 44, LeastBalloon = 51;
    public const double LetterSize = 14;
    const double Leading = 2;
    /// <summary>The frames a whisper plays, and a system or gift note.</summary>
    public const int WhisperFrames = 17, GrowFrames = 18;
    const double GrowMs = 300, LeaveMs = 150, Overshoot = 1.70158, SmallAtFirst = .8;
    const int LeaveFrames = 9;

    readonly Func<uint> now;
    readonly AsTextFormat format;
    readonly AsTextField ruler;
    readonly List<Row> rows = new();
    NoticeClock clock;
    double letters = LetterSize, widest = WidestField, room;
    uint since, lasts;
    int most = 1, leave;
    bool hangs, atLeft;

    /// <summary>The notes, the oldest first.</summary>
    public IReadOnlyList<Row> Rows => rows;
    protected override int TooltipId => -23;

    public NativeWhisperNotify(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (this.now, clock) = (now, new(now()));
        ruler = (AsTextField)host.RT.GetClass("flash.text.TextField").Construct();
        (ruler.multiline, ruler.wordWrap) = (true, true);
        format = (AsTextFormat)host.RT.GetClass("flash.text.TextFormat").Construct();
        (format.font, format.size, format.leading) = ("$Font_SD_Neo_1", Rt.Num(LetterSize), Rt.Num(Leading));
        Size();
    }

    public static NativePartHost NewHost(WhisperNotifyController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(Bounds);
        return host;
    }

    internal void Init(int most, int lasts) => (this.most, this.lasts) = (Math.Max(1, most), (uint)Math.Max(0, lasts));

    internal void Add(Kind kind, string key, string picture, string text, BagSlotLook look = null)
    {
        var row = new Row { Kind = kind, Key = key, Picture = picture, Text = text, Look = look };
        Measure(row);
        if (rows.Count == 0)
        {
            clock.Rest(now());
            foot = row.Height;
        }
        rows.Add(row);
        since = now();
        Settle();
        Mark();
    }

    /// <summary>A sender's picture came: every note of theirs shows it.</summary>
    internal void Show(string key, string picture)
    {
        foreach (var row in rows)
        {
            if (row.Key != key || row.Kind == Kind.Gift || row.Picture == picture) continue;
            row.Picture = picture;
            row.Version++;
            Mark();
        }
    }

    // ---- sizes

    /// <summary>The size the canvas draws the letters in.</summary>
    public void Letters(double size)
    {
        if (size == letters) return;
        letters = size;
        Size();
        Again();
    }

    /// <summary>What a phone gives the notes: they hang from the upper edge with their right sides in line (or their left ones), the newest
    /// first, as wide and as high as this, also wider than the client's. Null: they stand on their lower edge, as wide as the client's.</summary>
    public (double Wide, double High, bool AtLeft)? PhoneRoom
    {
        get => hangs ? (widest + SystemMore, room, atLeft) : null;
        set
        {
            double wide = value is { } v ? Math.Max(60, Math.Floor(v.Wide - SystemMore)) : WidestField;
            var now = (value.HasValue, wide, value?.High ?? 0, value?.AtLeft ?? false);
            if (now == (hangs, widest, room, atLeft)) return;
            (hangs, widest, room, atLeft) = now;
            Size();
            Again();
        }
    }

    void Size()
    {
        ruler.Box = new RectD(-2, -2, widest, LeastField);
        format.size = Rt.Num(letters);
        ruler.Format = format;
    }

    void Again()
    {
        foreach (var row in rows) Measure(row);
        if (rows.Count > 0) foot = rows[0].Height;
        Settle();
        MarkAll();
    }

    /// <summary>What a balloon is wider than its field: the text of a whisper begins behind the balloon's round side, the others' behind
    /// the picture in it.</summary>
    const double WhisperMore = 15, SystemMore = 75;
    public const double WidestNote = WidestField + SystemMore;

    /// <summary>The widest field of the notes now, the wrapping of their words.</summary>
    public double Widest => widest;

    void Measure(Row row)
    {
        ruler.Format = format;
        ruler.htmlText = row.Text;
        Fit(row, Rt.ToNumber(ruler.textWidth), Rt.ToNumber(ruler.textHeight));
        row.Version++;
    }

    static void Fit(Row row, double wide, double high)
    {
        (row.TextW, row.TextH) = (wide, high);
        row.FieldW = wide + 5;
        // two lines fit the balloon as it is
        row.FieldH = high + 4 <= LeastField ? LeastField : high + 8;
        row.BalloonW = row.FieldW + (row.Kind == Kind.Whisper ? WhisperMore : SystemMore);
        row.BalloonH = row.FieldH == LeastField ? LeastBalloon : row.FieldH + 8;
    }

    /// <summary>The size of a note's words as they are drawn: at some sizes their lines break elsewhere than the ruler's, and the balloon
    /// holds the drawn ones too.</summary>
    public void Holds(Row row, double wide, double high)
    {
        // the field has a unit to spare
        if (wide <= row.TextW + 1 && high <= row.TextH + 1) return;
        Fit(row, Math.Max(wide, row.TextW), Math.Max(high, row.TextH));
        if (row == rows[0]) foot = row.Height;
        Settle();
    }

    // ---- time

    bool anew;
    public override void MarkAll() { anew = true; Mark(); }

    /// <summary>All words are to be written again (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (rows.Count == 0) return;
        for (int n = clock.Frames(now(), PicturesComing); n > 0; n--) Turn();
    }

    internal void Turn()
    {
        if (rows.Count == 0) return;
        bool moved = false;
        foreach (var row in rows)
        {
            if (row.Frame >= (row.Kind == Kind.Whisper ? WhisperFrames : GrowFrames)) continue;
            row.Frame++;
            moved = true;
        }
        if (leave > 0)
        {
            moved = true;
            if (++leave > LeaveFrames - 1)
            {
                rows.RemoveAt(0);
                leave = 0;
            }
        }
        else if (rows.Count > most || hangs && rows.Count > 1 && Together() > room)
        {
            // one too many goes at once; the others keep the time they have
            (leave, moved) = (1, true);
        }
        else if (unchecked(now() - since) >= lasts)
        {
            (leave, since, moved) = (1, now(), true);
        }
        if (!moved) return;
        Settle();
        Mark();
    }

    /// <summary>What the hanging notes take below their place, in the units they are drawn in: the widest and all their heights.</summary>
    public RectD Taken
    {
        get
        {
            double wide = 0;
            foreach (var row in rows) wide = Math.Max(wide, row.Width);
            return new(atLeft ? 0 : -wide, 0, wide, Together());
        }
    }

    double Together()
    {
        double high = 0;
        foreach (var row in rows) high += row.Height;
        return high;
    }

    /// <summary>The movie's tweens count whole milliseconds.</summary>
    static double Part(int frame, double ms) => Math.Min(1, Math.Floor(frame * NoticeClock.FrameMs + .001) / ms);

    static double Grown(int frame)
    {
        double t = Part(frame, GrowMs) - 1;
        return SmallAtFirst + (1 - SmallAtFirst) * (t * t * ((Overshoot + 1) * t + Overshoot) + 1);
    }

    // the lower edge of the lowest note: the first of them stands with its upper edge at the place, and those that come while there
    // are any stand on it
    double foot;

    /// <summary>Where every note stands in this frame.</summary>
    void Settle()
    {
        double gone = leave > 0 ? 1 - Math.Pow(1 - Part(leave, LeaveMs), 5) : 0;
        double y = hangs ? Together() : foot;
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            y -= row.Height;
            row.Scale = row.Kind == Kind.Whisper ? 1 : Grown(row.Frame);
            row.X = row.Width * (1 - row.Scale) / 2 - (hangs && !atLeft ? row.Width : 0);
            row.Alpha = i == 0 ? 1 - gone : 1;
            // from a hanging list only the last one falls, from a standing one all come down
            row.Y = y + (leave > 0 && (i == 0 || !hangs) ? rows[0].Height * gone : 0);
        }
    }

    // nothing of the notes takes the mouse
    protected override void AddHits(AsGraphics g) { }
    public override object At(double x, double y) => null;
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => default;
}
