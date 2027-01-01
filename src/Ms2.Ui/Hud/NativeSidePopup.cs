using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The npc talk at the screen's side without its movie (ours): <see cref="SidePopupTalkController"/> adds the popups, a canvas draws them.
/// A talk, the field war's and the wedding hall's popup share one place and wait for each other; a movie, a cut-in and the talk at the
/// bottom each have one of their own. The two with an entry fold into a button at the screen's edge when their time is over, until the
/// event is. Measured on the running movie, frame by frame.
/// </summary>
/// <remarks>Two things are not as in the movie. It forgets a popup that waits when another of the shown one's kind comes, and after the
/// wedding hall's popup shows none that waits any more: here each has its turn.</remarks>
public sealed class NativeSidePopup : NativeHudPart
{
    /// <summary>The kinds, by the numbers of the popup's data.</summary>
    public enum Kind { Talk, Movie, CutIn, Bottom, FieldWar, Wedding }

    /// <summary>What a press can meet.</summary>
    public enum Spot { None, WarEnter, WarFold, WeddingEnter, WeddingFold, WarOpen, WeddingOpen }

    /// <summary>A popup as it was given, with what it has played.</summary>
    public sealed class Popup
    {
        public Kind Kind { get; init; }
        /// <summary>The words, html.</summary>
        public string Text { get; init; } = "";
        /// <summary>The picture of who speaks.</summary>
        public string Picture { get; init; } = "";
        public string Movie { get; init; } = "";
        public double Volume { get; init; }
        public string Tile { get; init; } = "";
        public string Map { get; init; } = "";
        public string Voice { get; init; } = "";
        public string Sound { get; init; } = "";
        public string Expire { get; init; } = "";
        public string Number { get; init; } = "";
        public string Hall { get; init; } = "";
        public string Date { get; init; } = "";
        /// <summary>The couple as they were given; <see cref="NameOf"/> says how they are shown.</summary>
        public string Groom { get; init; } = "";
        public string Bride { get; init; } = "";
        public string Npc { get; init; } = "";
        /// <summary>Tickets for more than one wedding: the press opens the list of the halls.</summary>
        public bool Several { get; init; }
        /// <summary>The frames until it leaves; null: when its movie is over.</summary>
        public int? Lasts { get; init; }

        /// <summary>The frames since it came.</summary>
        public int Age { get; internal set; }
        internal int Leaves = -1;
        public bool Leaving => Leaves >= 0;
        /// <summary>The frame its clip shows.</summary>
        public int Frame { get; internal set; }
        /// <summary>Counts how often it came: its movie begins anew.</summary>
        public int Turn { get; internal set; }
    }

    /// <summary>The button a popup folded into.</summary>
    public sealed class Fold
    {
        public Popup Of { get; init; }
        public int Age { get; internal set; }
        internal int Leaves = -1;
        public bool Leaving => Leaves >= 0;
        public int Frame { get; internal set; }
        /// <summary>The time it goes; null: with the field.</summary>
        internal uint? Until;
    }

    /// <summary>A clip's time and place: the frame its leaving begins at, its frames, and where it stands on a stage of the layout's
    /// size. On another one it keeps to the middle or the right side (<paramref name="Across"/> 0.5 or 1), and to the lower side.</summary>
    readonly record struct Clip(int Leave, int Frames, double X, double Y, double Across = 0, double Down = 0);

    static readonly Clip[] Clips =
    [
        new(50, 76, 0, 300), new(31, 59, 1325, 33, 1), new(25, 47, -14, 85, 0, 1), new(21, 35, 661.5, 609.9, .5, 1), new(50, 76, 0, 300), new(50, 62, 0, 250),
    ];
    static readonly Clip WarClip = new(13, 26, 0, 700), WeddingClip = new(11, 20, 0, 710);

    /// <summary>What a popup takes for itself on a phone, in its own units: the speaker small, the words beside them.</summary>
    static readonly RectD[] PhoneBoxes = [new(0, 0, 540, 240), new(0, 0, 580, 370), new(0, 0, 420, 420), new(0, 0, 597, 216), new(0, 0, 616, 240), new(0, 0, 652, 302)];

    /// <summary>The height of a popup's letters in its own units, 0 for one without words.</summary>
    public static double LetterOf(Kind kind) => kind switch { Kind.Talk => 22, Kind.Bottom => 20, Kind.FieldWar => 18, Kind.Wedding => 16, _ => 0 };
    /// <summary>The height of its buttons there, 0 for one without.</summary>
    public static double ButtonOf(Kind kind) => kind switch { Kind.FieldWar => PhoneButton, Kind.Wedding => WeddingButton, _ => 0 };
    public RectD PhoneBox(Kind kind)
    {
        if (kind == Kind.CutIn && cutIn.W > 0) return cutIn;
        var plain = PhoneBoxes[(int)kind];
        return plain with { Y = -Grown(kind), H = plain.H + Grown(kind) };
    }
    /// <summary>The canvas has the picture that cuts in: they are of several sizes, and all there is of the popup.</summary>
    public void CutInStands(double x, double y, double w, double h) => cutIn = new RectD(x, y, w, h);
    RectD cutIn;
    static bool HasFold(Kind kind) => kind is Kind.FieldWar or Kind.Wedding;

    // the message boxes on a phone, and the buttons in them
    public const double PhoneSpeaker = .5, PhoneMessageX = 238, PhoneButton = 70, PhoneEnterW = 210;
    /// <summary>The invitation is higher, so on a small screen it is drawn smaller: its buttons are larger for that.</summary>
    const double WeddingButton = 84;

    readonly Func<uint> now;
    readonly Func<string, int> secondsTo;
    readonly Popup[] shown = new Popup[Clips.Length];
    readonly Fold[] folds = new Fold[2];
    readonly List<Popup> waiting = new();
    readonly (double X, double Y, double Scale)?[] seats = new (double, double, double)?[Clips.Length + 2];
    readonly double[] grown = new double[Clips.Length];
    readonly Player player;
    (double W, double H) stage;
    NoticeClock clock;
    Kind? main;
    bool phone;
    Spot over, down;
    int turns;

    protected override int TooltipId => -16;

    /// <summary>A popup came: who speaks and what is heard, by its kind.</summary>
    internal Action<Popup> Came = static _ => { };
    internal Action<Kind> Gone = static _ => { };
    /// <summary>A player's name as it is shown: the streamer mode has another one, also for a popup that is folded meanwhile.</summary>
    public string NameOf(string name) => ShownName(name);
    internal Func<string, string> ShownName = static name => name;
    internal Action EnterWar = static () => { };
    /// <summary>The number of the wedding, empty for the list.</summary>
    internal Action<string> EnterWedding = static _ => { };

    /// <param name="secondsTo">The seconds until a popup's end time.</param>
    public NativeSidePopup(UiHost host, AsDisplayObject clip, Func<uint> now, Func<string, int> secondsTo) : base(host, clip)
    {
        (this.now, this.secondsTo, clock) = (now, secondsTo, new(now()));
        player = host.Player;
        stage = (player.StageW, player.StageH);
        Listen("mouseDown", () => Down(UnderMouse() is Spot s ? s : Spot.None));
        Listen("mouseUp", () => Down(Spot.None));
    }

    public static NativePartHost NewHost(SidePopupTalkController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(new RectD(0, 0, 1, 1));
        return host;
    }

    // ---- what shows

    public Popup Shown(Kind kind) => shown[(int)kind];
    /// <summary>The folded popup's button: the field war's or the wedding hall's.</summary>
    public Fold FoldOf(Kind kind) => folds[kind == Kind.Wedding ? 1 : 0];
    public int Waiting => waiting.Count;
    public bool Any
    {
        get
        {
            foreach (var p in shown) if (p != null) return true;
            return folds[0] != null || folds[1] != null;
        }
    }

    internal void Add(Popup p)
    {
        if (p.Expire.Length > 0 && HasFold(p.Kind) && secondsTo(p.Expire) <= 0) return;      // it is over already
        if (!Any) clock.Rest(now());
        if (p.Kind is Kind.Movie or Kind.CutIn or Kind.Bottom) { Start(p); return; }
        if (main is { } kind && !(kind == p.Kind && waiting.Count == 0))
        {
            for (int i = waiting.Count - 1; i >= 0; i--) if (waiting[i].Kind == p.Kind) waiting.RemoveAt(i);
            waiting.Add(p);
            return;
        }
        main = p.Kind;
        Start(p);
    }

    void Start(Popup p)
    {
        (p.Age, p.Leaves, p.Frame, p.Turn) = (0, -1, 0, ++turns);
        shown[(int)p.Kind] = p;
        if (HasFold(p.Kind) && FoldOf(p.Kind) is { Leaving: false } fold) fold.Leaves = fold.Age;
        Came(p);
        Changes();
    }

    /// <summary>A folded popup comes again. It never lies over another one in the place they share: that one goes first.</summary>
    void Open(Popup p)
    {
        if (main is not { } kind || kind == p.Kind)
        {
            main = p.Kind;
            Start(p);
            return;
        }
        // a newer one of its kind that waits stands for it
        int newer = waiting.FindIndex(w => w.Kind == p.Kind);
        if (newer >= 0)
        {
            p = waiting[newer];
            waiting.RemoveAt(newer);
        }
        waiting.Insert(0, p);
        Leave(shown[(int)kind]);
    }

    /// <param name="inTurn">In the frame that is being made; else from the next one on.</param>
    void Leave(Popup p, bool inTurn = false)
    {
        if (p.Leaving) return;
        p.Leaves = inTurn ? p.Age : p.Age + 1;
        p.Frame = Clips[(int)p.Kind].Leave;
        if (HasFold(p.Kind))
        {
            int left = p.Expire.Length > 0 ? secondsTo(p.Expire) : 0;
            if (p.Expire.Length == 0 || left > 0)
                folds[p.Kind == Kind.Wedding ? 1 : 0] = new Fold { Of = p, Until = p.Expire.Length == 0 ? null : unchecked(now() + (uint)left * 1000u) };
        }
        Changes();
    }

    void Changes()
    {
        HitsChanged();
        Mark();
    }

    /// <summary>The movie a popup shows is over.</summary>
    public void MovieEnded(Popup p)
    {
        if (shown[(int)Kind.Movie] == p) Leave(p);
    }

    // ---- time

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (!Any) return;
        if (stage != (player.StageW, player.StageH))
        {
            stage = (player.StageW, player.StageH);
            Changes();
        }
        for (int n = clock.Frames(now(), PicturesComing); n > 0 && Any; n--) Turn();
    }

    internal void Turn()
    {
        bool moved = false;
        for (int i = 0; i < shown.Length; i++)
        {
            if (shown[i] is not { } p) continue;
            var clip = Clips[i];
            p.Age++;
            if (!p.Leaving && p.Lasts is { } lasts && p.Age >= lasts) Leave(p, true);
            int frame = p.Leaving ? clip.Leave + 1 + p.Age - p.Leaves : Math.Min(p.Age, clip.Leave - 1);
            if (frame >= clip.Frames - 1) { End(p); continue; }
            if (frame == p.Frame && p.Age > LastMove) continue;
            p.Frame = frame;
            moved = true;
        }
        for (int i = 0; i < folds.Length; i++)
        {
            if (folds[i] is not { } fold) continue;
            var clip = i == 1 ? WeddingClip : WarClip;
            fold.Age++;
            int frame = fold.Leaving ? clip.Leave + fold.Age - fold.Leaves : Math.Min(fold.Age, clip.Leave - 1);
            if (frame >= clip.Frames - 1 || fold.Until is { } until && unchecked((int)(now() - until)) >= 0)
            {
                folds[i] = null;
                Changes();
                continue;
            }
            fold.Frame = frame;
            moved = true;       // its lights go round
        }
        if (moved) Mark();
    }

    /// <summary>The frame after which nothing in a standing popup moves.</summary>
    const int LastMove = 51;

    void End(Popup p)
    {
        shown[(int)p.Kind] = null;
        Changes();
        Gone(p.Kind);
        if (main != p.Kind) return;
        main = null;
        while (main == null && waiting.Count > 0)
        {
            var next = waiting[0];
            waiting.RemoveAt(0);
            Add(next);
        }
    }

    public override void MarkAll() { Anew = true; Mark(); }

    /// <summary>All words are to be written again; the canvas takes it back.</summary>
    public bool Anew { get; set; }

    // ---- places

    (double, double, double) Home(int seat)
    {
        var clip = seat < Clips.Length ? Clips[seat] : seat == Clips.Length ? WarClip : WeddingClip;
        double x = clip.X + (player.StageW - NativeSystemText.StageW) * clip.Across, y = clip.Y + (player.StageH - NativeSystemText.StageH) * clip.Down;
        if (seat < Clips.Length || finger == 0) return (x, y, 1);
        var own = OwnBox(seat == Clips.Length ? Spot.WarOpen : Spot.WeddingOpen);
        double scale = Math.Max(1, finger / Math.Min(own.W, own.H));
        return (x, y + own.H * (1 - scale), scale);     // its lower edge stays
    }

    double finger;

    /// <summary>What a finger needs, in stage units: the buttons that popups fold into are not smaller. 0 for the original's size.</summary>
    public double Finger
    {
        get => finger;
        set
        {
            if (finger == value) return;
            finger = value;
            Changes();
        }
    }

    static int SeatOf(Kind kind, bool folded) => folded ? Clips.Length + (kind == Kind.Wedding ? 1 : 0) : (int)kind;

    /// <summary>Where a popup, or the button it folded into, stands on the stage.</summary>
    public (double X, double Y, double Scale) Seat(Kind kind, bool folded = false) => seats[SeatOf(kind, folded)] ?? Home(SeatOf(kind, folded));

    /// <summary>A phone puts it elsewhere, and draws it in the form for fingers; null: the original's place.</summary>
    public void SeatAt(Kind kind, bool folded, (double X, double Y, double Scale)? at)
    {
        int i = SeatOf(kind, folded);
        if (seats[i] == at) return;
        seats[i] = at;
        if (folded ? FoldOf(kind) != null : shown[i] != null) Changes();
    }

    /// <summary>The form for fingers: the speaker small, no plate behind, large buttons.</summary>
    public bool Phone
    {
        get => phone;
        set
        {
            if (phone == value) return;
            phone = value;
            Anew = true;
            Changes();
        }
    }

    /// <summary>How much a popup's bubble is higher than the original's plain one, for a longer text: it grows upwards.</summary>
    public double Grown(Kind kind) => grown[(int)kind];
    /// <summary>The width of the entry into the field war: its word and a rim.</summary>
    public double EnterW { get; private set; } = 70;

    /// <summary>The canvas measured the words.</summary>
    public void Measured(Kind kind, double grows, double enterW)
    {
        if (grown[(int)kind] == grows && EnterW == enterW) return;
        (grown[(int)kind], EnterW) = (grows, enterW);
        HitsChanged();
    }

    /// <summary>The place of a button on the stage.</summary>
    public RectD Box(Spot spot)
    {
        var (kind, folded) = spot switch
        {
            Spot.WarEnter or Spot.WarFold => (Kind.FieldWar, false),
            Spot.WeddingEnter or Spot.WeddingFold => (Kind.Wedding, false),
            Spot.WarOpen => (Kind.FieldWar, true),
            _ => (Kind.Wedding, true),
        };
        var (x, y, scale) = Seat(kind, folded);
        var own = OwnBox(spot);
        return new RectD(x + own.X * scale, y + own.Y * scale, own.W * scale, own.H * scale);
    }

    /// <summary>The room of the buttons the popups fold into, for one that has folded or will; empty for the others.</summary>
    public RectD ButtonRoom
    {
        get
        {
            bool war = Buttoned(Kind.FieldWar), wedding = Buttoned(Kind.Wedding);
            if (!war && !wedding) return default;
            var (a, b) = (Box(war ? Spot.WarOpen : Spot.WeddingOpen), Box(wedding ? Spot.WeddingOpen : Spot.WarOpen));
            double x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
            return new RectD(x, y, Math.Max(a.X + a.W, b.X + b.W) - x, Math.Max(a.Y + a.H, b.Y + b.H) - y);

            bool Buttoned(Kind kind) => shown[(int)kind] != null || FoldOf(kind) != null;
        }
    }

    /// <summary>The place of a button in its popup's own space.</summary>
    public RectD OwnBox(Spot spot)
    {
        bool several = shown[(int)Kind.Wedding] is { Several: true };
        return spot switch
        {
            Spot.WarEnter when phone => new(PhoneMessageX + (301 - PhoneEnterW) / 2, 84, PhoneEnterW, PhoneButton),
            Spot.WarEnter => new(440.5 - EnterW / 2, 9, EnterW, 31),
            Spot.WarFold when phone => new(PhoneMessageX + 301 + 4, 10 - Grown(Kind.FieldWar), PhoneButton, PhoneButton),
            Spot.WarFold => new(561, -58 - Grown(Kind.FieldWar), 23.4, 24.3),
            Spot.WeddingEnter when phone => new(PhoneMessageX + (323 - 3 * WeddingButton) / 2, 198, 3 * WeddingButton, WeddingButton),
            Spot.WeddingEnter => several ? new(345, 86, 200, 31) : new(395, 86, 100, 31),
            Spot.WeddingFold when phone => new(PhoneMessageX + 323 + 6, several ? 80 : 0, WeddingButton, WeddingButton),
            Spot.WeddingFold => new(577, several ? -29 : -109, 23.4, 24.3),
            Spot.WarOpen => new(0, 0, 98, 103),
            Spot.WeddingOpen => new(0, 0, 76, 86),
            _ => default,
        };
    }

    // ---- presses

    static readonly Spot[] Spots = [Spot.WarEnter, Spot.WarFold, Spot.WeddingEnter, Spot.WeddingFold, Spot.WarOpen, Spot.WeddingOpen];
    static readonly object[] Hits = Array.ConvertAll(Enum.GetValues<Spot>(), static s => (object)s);

    /// <summary>Whether a button takes a press now.</summary>
    public bool Takes(Spot spot) => spot switch
    {
        Spot.WarEnter or Spot.WarFold => shown[(int)Kind.FieldWar] is { Leaving: false },
        Spot.WeddingEnter or Spot.WeddingFold => shown[(int)Kind.Wedding] is { Leaving: false },
        Spot.WarOpen => folds[0] is { Leaving: false },
        Spot.WeddingOpen => folds[1] is { Leaving: false },
        _ => false,
    };

    /// <summary>How a button looks: "up", "over" or "down".</summary>
    public string LookOf(Spot spot) => spot != over ? "up" : spot == down ? "down" : "over";

    protected override void AddHits(AsGraphics g)
    {
        foreach (var spot in Spots)
        {
            if (!Takes(spot)) continue;
            var b = Box(spot);
            g.drawRect(b.X, b.Y, b.W, b.H);
        }
    }

    public override object At(double x, double y)
    {
        foreach (var spot in Spots)
            if (Takes(spot) && Box(spot) is var b && x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H) return Hits[(int)spot];
        return null;
    }

    protected override void HoverChanged(object hit)
    {
        var spot = hit is Spot s ? s : Spot.None;
        if (spot == over) return;
        over = spot;
        Mark();
    }

    void Down(Spot spot)
    {
        if (down == spot) return;
        down = spot;
        Mark();
    }

    uint entered;
    bool hasEntered;
    /// <summary>The time in which a second press on an entry is not sent: the field changes meanwhile.</summary>
    public const uint EntryPause = 1000;

    public override void Press(object hit)
    {
        if (hit is not Spot spot || !Takes(spot)) return;
        UiSound.Play(UiSound.ButtonClick);
        switch (spot)
        {
            case Spot.WarEnter or Spot.WeddingEnter:
                if (hasEntered && unchecked(now() - entered) < EntryPause) return;
                (entered, hasEntered) = (now(), true);
                if (spot == Spot.WarEnter) EnterWar();
                else EnterWedding(shown[(int)Kind.Wedding].Number);
                break;
            case Spot.WarFold: Leave(shown[(int)Kind.FieldWar]); break;
            case Spot.WeddingFold: Leave(shown[(int)Kind.Wedding]); break;
            case Spot.WarOpen: Open(folds[0].Of); break;
            case Spot.WeddingOpen: Open(folds[1].Of); break;
        }
    }

    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => hit is Spot spot ? Box(spot) : default;
}
