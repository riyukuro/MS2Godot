using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The page of a story chapter drawn by the engine: the chapter's name over the darkened screen, or at its end the open book with
/// its story and rewards. It takes the mouse on the whole screen while it is up, as the movie does. A name goes by itself; the book
/// stays until its button is pressed.
/// </summary>
/// <remarks>The times are those of the running movie. Two things are ours: the button takes a press only once it can be seen (in the
/// movie a click in the first two seconds closed a book nobody had read), and a screen too small for the page shows it smaller, with
/// its button (the movie's stood below the edge at a large interface size).</remarks>
public sealed class NativeChapterBook : NativeHudPart
{
    /// <summary>A reward's line: its picture, its name and how many, empty for none.</summary>
    public sealed record Reward(string Icon, string Name, string Count);

    /// <summary>What the page shows. <see cref="Lasts"/>: the frames a chapter's name stands, 0 for a book.</summary>
    public sealed record Page(string Chapter, int Lasts, string Story = "", string Picture = "", IReadOnlyList<Reward> Rewards = null)
    {
        public bool IsBook => Lasts == 0;
    }

    public enum Spot { None, Ground, Story, Ok, Up, Down, Thumb, Track }

    /// <summary>The frames of the movie's clips: the last of the coming, the first of the going, and the one at which the page is over.</summary>
    const int GroundStands = 119, NameStands = 118, NameEnds = 236, BookStands = 168, BookLeaves = 169, BookEnds = 207;
    /// <summary>The name comes a second after the ground behind it, and goes a second before it.</summary>
    const int NameWaits = 60, GroundWaits = 60;
    /// <summary>From here on the book can be seen.</summary>
    const int BookSeen = 109;

    /// <summary>The room of a page: a chapter's name, the book with the sign over it, and the book alone, which is all a phone shows.</summary>
    public static readonly RectD NameRoom = new(0, 0, 1399, 758), BookRoom = new(0, 0, 1196, 1002), PhoneBookRoom = new(0, 250, 1196, 752);
    /// <summary>Where the book lies in its page, and what of it takes the mouse, in the page's units.</summary>
    public static readonly (double X, double Y) BookAt = (-16, 250);
    public static readonly RectD StoryBox = new(188, 416, 336, 467), BarBox = new(534, 416, 22, 467), OkBox = new(761.9, 853.5, 168, 54);
    const double Arrow = 22;
    /// <summary>The bar is this wide for a finger, over both its sides.</summary>
    const double PhoneBar = 66;

    readonly Func<uint> now;
    readonly Player player;
    readonly ListScroll scroll = new();
    NoticeClock clock;
    (double W, double H) stage;
    Spot over, down;
    RectD? room;
    (double Y, int First)? pulled;
    int leaves = -1;
    double line = 1;

    protected override int TooltipId => -17;

    /// <summary>The page is over.</summary>
    internal Action Over = static () => { };

    public NativeChapterBook(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (this.now, player) = (now, host.Player);
        clock = new(now());
        stage = (player.StageW, player.StageH);
        scroll.Place(BarBox.X, BarBox.Y, BarBox.W, Arrow, BarBox.H - 2 * Arrow);
        scroll.ScrollSpeed = () => host.Model.EffectiveUiScrollSpeed;
        scroll.Moved = Mark;
        Listen("mouseDown", () => Down(UnderMouse()));
        On(Root, "mouseWheel", e => { if (e != null && e.delta != 0 && Shown is { IsBook: true }) scroll.Wheel(Math.Sign(e.delta)); });
        On(player.Stage, "mouseMove", _ => Pull());
        On(player.Stage, "mouseUp", _ => Release());

        void On(AsObject to, string type, Action<AsMouseEvent> then) =>
            host.Invoke(to, "addEventListener", type, new AsPlainFunction(host.RT, new NativeMethod(type, (_, a) => { then(a.Length > 0 ? a[0] as AsMouseEvent : null); return Rt.Undef; })));
    }

    public static NativePartHost NewHost(ChapterBookController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(new RectD(0, 0, 1, 1));
        return host;
    }

    // ---- what shows

    public Page Shown { get; private set; }
    public int Age { get; private set; }
    public bool Leaving => leaves >= 0;

    internal void Show(Page page)
    {
        (Shown, Age, leaves, Anew) = (page, 0, -1, true);
        clock.Rest(now());
        scroll.MoveTo(0);
        HitsChanged();
        Mark();
    }

    /// <summary>The story reads another way now (the streamer mode was switched); the page stays as it is.</summary>
    internal void Tell(string story)
    {
        if (Shown is not { IsBook: true } page || page.Story == story) return;
        Shown = page with { Story = story };
        MarkAll();
    }

    /// <summary>The frame of the name's or the book's clip.</summary>
    public int Frame =>
        Shown is not { } p ? 0
        : p.IsBook ? Leaving ? BookLeaves + Age - leaves : Math.Min(Age, BookStands)
        : Age < p.Lasts ? Math.Clamp(Age - NameWaits, 0, NameStands) : NameStands + 2 + Age - p.Lasts;

    /// <summary>The frame of the ground's clip.</summary>
    public int GroundFrame =>
        Shown is not { } p ? 0
        : p.IsBook ? Leaving ? GroundStands + 1 + Age - leaves : Math.Min(Age, GroundStands)
        : Age < p.Lasts + GroundWaits ? Math.Min(Age, GroundStands) : GroundStands + 2 + Age - p.Lasts - GroundWaits;

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (Shown == null) return;
        if (stage != (player.StageW, player.StageH))
        {
            stage = (player.StageW, player.StageH);
            HitsChanged();
            Mark();
        }
        uint at = now();
        if (scroll.Repeating) scroll.Advance(unchecked(at - stepped) / 1000.0);
        stepped = at;
        for (int n = clock.Frames(at, PicturesComing); n > 0 && Shown != null; n--) Turn();
    }
    uint stepped;

    internal void Turn()
    {
        int frame = Frame, ground = GroundFrame;
        bool seen = Takes(Spot.Ok);
        Age++;
        if (Frame >= (Shown.IsBook ? BookEnds : NameEnds))
        {
            Shown = null;
            HitsChanged();
            Mark();
            Over();
            return;
        }
        if (seen != Takes(Spot.Ok)) HitsChanged();
        // the lights of the sign over a book go round while it stands
        if (Shown.IsBook && !Phone || Frame != frame || GroundFrame != ground) Mark();
    }

    public override void MarkAll() { Anew = true; Mark(); }

    /// <summary>The page is to be drawn from the start; the canvas takes it back.</summary>
    public bool Anew { get; set; }

    // ---- places

    /// <summary>On a phone the room the page may take, in the stage's units; null: the whole screen, in the original's form.</summary>
    public RectD? PhoneRoom
    {
        get => room;
        set
        {
            if (Nullable.Equals(room, value)) return;
            if (room.HasValue != value.HasValue) Anew = true;
            room = value;
            HitsChanged();
            Mark();
        }
    }
    public bool Phone => room.HasValue;

    /// <summary>Where the page's corner is on the stage, and how large it is drawn: in the middle, and never larger than there is room.</summary>
    public (double X, double Y, double Scale) Seat
    {
        get
        {
            var own = Shown is { IsBook: false } ? NameRoom : Phone ? PhoneBookRoom : BookRoom;
            var into = room ?? new RectD(0, 0, player.StageW, player.StageH);
            double scale = Math.Min(Phone ? MostOnPhone : 1, Math.Min(into.W / own.W, into.H / own.H));
            return (into.X + (into.W - own.W * scale) / 2 - own.X * scale, into.Y + (into.H - own.H * scale) / 2 - own.Y * scale, scale);
        }
    }
    const double MostOnPhone = 2;
    /// <summary>How much larger a phone's button is, in the room under the rewards; a finger may miss it by a little.</summary>
    public const double OkOnPhone = 1.32;
    static readonly RectD PhoneOk = new(OkBox.X - OkBox.W * (OkOnPhone - 1) / 2, 847, OkBox.W * OkOnPhone, OkBox.H * OkOnPhone);
    public static readonly RectD PhoneOkPress = new(PhoneOk.X - 16, PhoneOk.Y - 14, PhoneOk.W + 32, PhoneOk.H + 30);

    /// <summary>The bar of a story that is longer than its page.</summary>
    public ListScroll Scroll => scroll;
    /// <summary>How far the story is moved up: by whole lines.</summary>
    public double Offset => scroll.First * line;

    /// <summary>The canvas measured the story: the height of its text, from one line to the next, and of a line without the gap under it.</summary>
    public void Measured(double height, double pitch, double lineHeight)
    {
        line = Math.Max(1, pitch);
        double gap = Math.Max(0, pitch - lineHeight);      // none under the last line
        // the text's field has a rim of two units
        int shown = Math.Max(1, (int)((StoryBox.H - 4 + gap) / line));
        scroll.SetRows(Math.Max(shown, (int)Math.Round((height + gap) / line)), shown);
        LinesHeight = shown * line - gap;
        HitsChanged();
    }
    /// <summary>The height of the lines of the story that are seen at once.</summary>
    public double LinesHeight { get; private set; }

    /// <summary>The place of a part on the page, in the page's units.</summary>
    public RectD Box(Spot spot) => spot switch
    {
        Spot.Story => StoryBox,
        Spot.Ok => Phone ? PhoneOk : OkBox,
        Spot.Up => BarBox with { H = Arrow },
        Spot.Down => BarBox with { Y = BarBox.Y + BarBox.H - Arrow, H = Arrow },
        Spot.Thumb => BarBox with { Y = scroll.ThumbY, H = scroll.ThumbHeight },
        Spot.Track => BarBox,
        _ => default,
    };

    /// <summary>The place of a part of the page on the stage; the ground's is the whole of it.</summary>
    public RectD PlaceOf(Spot spot)
    {
        if (spot == Spot.Ground) return new RectD(0, 0, player.StageW, player.StageH);
        var (x, y, scale) = Seat;
        var own = Box(spot);
        return new RectD(x + own.X * scale, y + own.Y * scale, own.W * scale, own.H * scale);
    }
    public override RectD PlaceOf(object hit) => hit is Spot spot ? PlaceOf(spot) : default;

    // ---- presses

    static readonly object[] Hits = Array.ConvertAll(Enum.GetValues<Spot>(), static s => (object)s);

    /// <summary>Whether a part of the page takes a press now.</summary>
    public bool Takes(Spot spot) => Shown is { } p && (spot == Spot.Ground || p.IsBook && !Leaving && Frame >= BookSeen && (spot is Spot.Ok or Spot.Story || scroll.Last > 0));

    protected override void AddHits(AsGraphics g)
    {
        if (Shown == null) return;
        g.drawRect(0, 0, player.StageW, player.StageH);
    }

    public override object At(double x, double y)
    {
        if (Shown == null) return null;
        if (!Takes(Spot.Ok)) return Hits[(int)Spot.Ground];
        var (px, py, scale) = Seat;
        (x, y) = ((x - px) / scale, (y - py) / scale);
        if (Within(Phone ? PhoneOkPress : OkBox, x, y)) return Hits[(int)Spot.Ok];
        if (scroll.Last > 0)
        {
            double wide = Phone && Math.Abs(x - BarBox.X - BarBox.W / 2) < PhoneBar / 2 ? BarBox.X + BarBox.W / 2 : x;
            if (scroll.PartAt(wide, y) is var part and not ScrollPart.None)
                return Hits[(int)(part switch { ScrollPart.Up => Spot.Up, ScrollPart.Down => Spot.Down, ScrollPart.Thumb => Spot.Thumb, _ => Spot.Track })];
        }
        return Hits[(int)(Within(StoryBox, x, y) ? Spot.Story : Spot.Ground)];

        static bool Within(RectD b, double x, double y) => x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H;
    }

    double MouseY()
    {
        var (_, y) = Root.GlobalToLocal(player.MouseX, player.MouseY);
        var (_, py, scale) = Seat;
        return (y - py) / scale;
    }

    /// <summary>How a part looks: "up", "over" or "down". The button stays pressed while the page it closed goes.</summary>
    public string LookOf(Spot spot) => spot == Spot.Ok && Leaving ? "down" : spot == Spot.Up && scroll.First == 0 || spot == Spot.Down && scroll.First == scroll.Last ? "disabled" : spot == down && (spot == over || spot == Spot.Thumb) ? "down" : spot == over ? "over" : "up";

    protected override void HoverChanged(object hit)
    {
        var spot = hit is Spot s ? s : Spot.None;
        if (spot == over) return;
        over = spot;
        Mark();
    }

    void Down(object hit)
    {
        down = hit is Spot spot ? spot : Spot.None;
        double y = MouseY();
        stepped = now();
        if (down is Spot.Up or Spot.Down or Spot.Thumb or Spot.Track)
            scroll.Press(down switch { Spot.Up => ScrollPart.Up, Spot.Down => ScrollPart.Down, Spot.Thumb => ScrollPart.Thumb, _ => ScrollPart.Track }, y);
        else if (down == Spot.Story && Phone && scroll.Last > 0) pulled = (y, scroll.First);
        Mark();
    }

    void Pull()
    {
        if (scroll.Dragging) scroll.Drag(MouseY());
        else if (pulled is { } from) scroll.MoveTo(from.First + (int)Math.Round((from.Y - MouseY()) / line));
    }

    void Release()
    {
        if (down == Spot.None) return;
        (down, pulled) = (Spot.None, null);
        scroll.Release();
        Mark();
    }

    public override void Press(object hit)
    {
        if (hit is not Spot.Ok || !Takes(Spot.Ok)) return;
        UiSound.Play(OkSound);
        leaves = Age;
        HitsChanged();
        Mark();
    }
    const string OkSound = "Chapterbook_ButtonClick";

    /// <summary>Ours: the key that closes things (or a pad's button for it) presses the book's button, so that one needs no mouse for it.
    /// True while the page is up: nothing opens under it.</summary>
    public bool PressKey()
    {
        if (Shown == null) return false;
        Press(Hits[(int)Spot.Ok]);
        return true;
    }

    public override AsTooltip TooltipOf(object hit) => null;
}
