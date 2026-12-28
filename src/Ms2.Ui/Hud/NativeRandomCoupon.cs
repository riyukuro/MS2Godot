using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The film of a drawn coupon without its movie (ours): <see cref="RandomCouponController"/> says what was drawn, a canvas shows it.
/// The card comes, turns over to its number, then its button; there it stands and nothing runs until the button is pressed, and it
/// leaves. It takes the mouse on the whole stage, as the movie does. All times and places are measured on the running movie.
/// </summary>
public sealed class NativeRandomCoupon : NativeHudPart
{
    public const double FrameMs = 1000.0 / 60;
    /// <summary>The frames of the card's timeline: its button comes, it is up, the card stands, it leaves, it is gone.</summary>
    public const int ButtonFrame = 213, ReadyFrame = 223, StillFrame = 331, LeaveFrame = 332, GoneFrame = 383;
    /// <summary>The frames of the dark ground: it stands, it leaves, it is gone.</summary>
    public const int GroundStill = 11, GroundLeave = 12, GroundGone = 24;
    /// <summary>The kinds of coupon that light the card up, and that set off the fireworks.</summary>
    public const int LitKind = 2, FireworkKind = 3;
    /// <summary>The card's own size, by which it stands in the middle, and its button on it.</summary>
    public const double CardWidth = 586, CardHeight = 318, ButtonX = 210, ButtonY = 323, ButtonWidth = 168, ButtonHeight = 54;
    /// <summary>The frames of a state of the button: it is under the mouse, held down; the last frame of each.</summary>
    const int UpEnd = 9, Over = 10, OverEnd = 19, Down = 20, DownEnd = 49;
    /// <summary>A long pause of the display stops the film for all but this, as the movie catches up no more in one picture.</summary>
    const double LongestMs = 4 * FrameMs;

    [Flags]
    public enum Marks { None = 0, Frame = 1, Texts = 2, Place = 4, All = 7 }

    /// <summary>What the mouse is over: the button, or the rest of the stage.</summary>
    public static readonly object Button = "button", Ground = "ground";

    readonly Func<uint> now;
    readonly Action ready, gone;
    uint stepped;
    double due;
    bool told, over, held;

    /// <summary>A part of a payment comes back; else a price is lowered.</summary>
    public bool Payback { get; private set; }
    /// <summary>The merets or the percent.</summary>
    public uint Number { get; private set; }
    public int Kind { get; private set; }
    /// <summary>Until when the coupon holds.</summary>
    public string Until { get; private set; } = "";
    public int Frame { get; private set; }
    public int GroundFrame { get; private set; }
    public int ButtonLook { get; private set; } = UpEnd;
    public bool Showing { get; private set; }
    public bool Leaving => Frame >= LeaveFrame;
    public bool Lit => Kind >= LitKind;
    public bool Fireworks => Kind >= FireworkKind;
    public double StageWidth { get; private set; }
    public double StageHeight { get; private set; }
    public double X { get; private set; }
    public double Y { get; private set; }
    public Marks Marked { get; private set; } = Marks.All;

    protected override int TooltipId => -36;

    /// <param name="now">The clock, in ms.</param>
    /// <param name="ready">The button is up: what was drawn may be shown.</param>
    /// <param name="gone">The film is over.</param>
    public NativeRandomCoupon(UiHost host, object clip, Func<uint> now, Action ready, Action gone) : base(host, clip)
    {
        (this.now, this.ready, this.gone, stepped) = (now, ready, gone, now());
        Listen("mouseDown", () => { if (!Pressable || UnderMouse() != Button) return; held = true; UiSound.Play(UiSound.ButtonClick); Look(); });
        Listen("mouseUp", () => { held = false; Look(); });
        Place();
    }

    public static NativePartHost NewHost(RandomCouponController c) => new(c, 1920, 1080);

    void Mark(Marks what) { Marked |= what; Mark(); }
    public override void MarkAll() => Mark(Marks.All);
    /// <summary>What is to be drawn again, once.</summary>
    public Marks TakeMarks() { var m = Marked; Marked = Marks.None; return m; }

    /// <summary>The stage has this size now: the ground covers it, the card stands in its middle.</summary>
    public void Place()
    {
        var (w, h) = (Host.Player.StageW, Host.Player.StageH);
        if (w == StageWidth && h == StageHeight) return;
        (StageWidth, StageHeight, X, Y) = (w, h, Math.Floor((w - CardWidth) / 2), Math.Floor((h - CardHeight) / 2));
        Mark(Marks.Place);
        HitsChanged();
    }

    /// <summary>Begins the film; <paramref name="stands"/>: as it stands after it, its button up already.</summary>
    public void Start(bool payback, uint number, int kind, string until, bool stands = false)
    {
        (Payback, Number, Kind, Until) = (payback, number, kind, until ?? "");
        (Frame, GroundFrame, told, held, ButtonLook) = (stands ? StillFrame : 0, stands ? GroundStill : 0, stands, false, UpEnd);
        (stepped, due, Showing) = (now(), 0, true);
        Mark(Marks.Frame | Marks.Texts);
        HitsChanged();
    }

    bool Pressable => Showing && Frame >= ReadyFrame && !Leaving;

    /// <summary>The button was pressed, or a key that means the same: the card leaves. Once, and not before its button is up.</summary>
    public void Leave()
    {
        if (!Pressable) return;
        (Frame, GroundFrame, due) = (LeaveFrame, GroundLeave, 0);
        Mark(Marks.Frame);
    }

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        uint at = now();
        double ms = unchecked(at - stepped);
        stepped = at;
        if (!Showing) return;
        Place();
        int still = Leaving ? GoneFrame : StillFrame;
        if (Frame == still && !Leaving && ButtonLook == EndOf(ButtonLook)) { due = 0; return; }
        due += Math.Min(ms, LongestMs);
        int run = (int)(due / FrameMs + 0.01);
        if (run == 0) return;
        due = Math.Max(0, due - run * FrameMs);
        Frame = Math.Min(still, Frame + run);
        GroundFrame = Math.Min(Leaving ? GroundGone : GroundStill, GroundFrame + run);
        ButtonLook = Math.Min(EndOf(ButtonLook), ButtonLook + run);
        Mark(Marks.Frame);
        if (!told && Frame >= ReadyFrame) { told = true; TipFollows(); ready(); }
        if (Frame == GoneFrame) { Showing = false; gone(); }
    }

    static int EndOf(int look) => look >= Down ? DownEnd : look >= Over ? OverEnd : UpEnd;

    void Look()
    {
        int from = !Pressable && !Leaving ? UpEnd : held && over ? Down : over ? Over : UpEnd;
        if (EndOf(from) == EndOf(ButtonLook)) return;
        ButtonLook = from;
        Mark(Marks.Frame);
    }

    protected override void HoverChanged(object hit)
    {
        over = hit == Button;
        if (!over) held = false;
        Look();
    }

    public override void Press(object hit) { if (hit == Button) Leave(); }

    protected override void AddHits(AsGraphics g) { if (StageWidth > 0) g.drawRect(0, 0, StageWidth, StageHeight); }
    public override object At(double x, double y) => PlaceOf(Button) is var b && Pressable && x >= b.X && y >= b.Y && x < b.X + b.W && y < b.Y + b.H ? Button : Ground;
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => hit == Button ? new(X + ButtonX, Y + ButtonY, ButtonWidth, ButtonHeight) : new(0, 0, StageWidth, StageHeight);
}
