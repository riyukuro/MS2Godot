using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The stance gauge without its movie (ours): <see cref="StanceBarController"/> says how long the stance holds and which step it has, a
/// canvas draws it. It fades in full, runs down evenly over the time that is left, flashes when it reaches a step and fades out when the
/// stance ends. Places, times and curves are measured on the running gauge, frame by frame. While it runs a frame costs the fill's new
/// width; an empty, a full or a hidden gauge asks for nothing.
/// </summary>
public sealed class NativeStanceBar : NativeHudPart
{
    public const double StageW = 1920, StageH = 1080;
    /// <summary>The gauge in the clip's own space.</summary>
    public static readonly RectD Room = new(-114, -12, 240, 60);
    public const int Steps = 3;
    const double FrameMs = 1000.0 / 60;
    /// <summary>The frames of the outer timeline: where it comes, where it rests, where it goes and where it is gone.</summary>
    public const int ShowFrame = 1, RestFrame = 48, HideFrame = 49, GoneFrame = 79;
    /// <summary>The frames of the inner timeline where each step begins and where it rests.</summary>
    static readonly (int First, int Last)[] StepFrames = [(0, 72), (73, 181), (182, 264)];

    [Flags]
    public enum Marks { None = 0, Fill = 1, Step = 2, Frame = 4, All = 7 }

    readonly AsDisplayObject clip;
    readonly Func<long> now;
    /// <summary>The longest time between two pictures the timelines catch up, in ms.</summary>
    const long CatchUp = (long)(4 * FrameMs);
    long came, turned, emptyAt, stepped;
    double whole = 1;
    bool running;
    int first, rest;

    public bool Showing { get; private set; }
    /// <summary>The frame of the outer timeline, which fades, and of the inner one, which flashes; both from 0.</summary>
    public int Frame { get; private set; }
    public int Inner { get; private set; }
    /// <summary>1 to 3.</summary>
    public int StepShown { get; private set; } = 1;
    /// <summary>The filled share, 0 to 1. The fill's left end moves to the right.</summary>
    public double Share { get; private set; } = 1;
    public Marks Marked { get; private set; } = Marks.All;

    protected override int TooltipId => -31;

    public NativeStanceBar(UiHost host, AsDisplayObject clip, Func<long> now) : base(host, clip) => (this.clip, this.now, stepped) = (clip, now, now());

    /// <summary>The time of the picture before this one: what begins now has run since then when the next one is drawn, as in the movie,
    /// though no longer than the movie catches up in one picture.</summary>
    long Before { get { long at = now(); return at - Math.Min(at - stepped, CatchUp); } }

    public static NativePartHost NewHost(StanceBarController c)
    {
        var host = new NativePartHost(c, StageW, StageH);
        host.SetArea(Room);
        return host;
    }

    void Mark(Marks what) { Marked |= what; Mark(); }
    public override void MarkAll() => Mark(Marks.All);
    /// <summary>What is to be drawn again, once.</summary>
    public Marks TakeMarks() { var m = Marked; Marked = Marks.None; return m; }

    /// <summary>The stance begins: the gauge comes full and is empty after <paramref name="remain"/> ms. Later times are shares of that, not of
    /// the stance's whole length. Without time left the gauge stays as it is.</summary>
    public void Start(uint remain)
    {
        if (remain == 0) return;
        whole = remain;
        Run(remain, 1);
        SetStep(1);
        (came, first, rest) = (Before, ShowFrame, RestFrame);
        Turn(ShowFrame);
        SetShowing(true);
    }

    /// <summary>The stance holds for <paramref name="remain"/> ms from now.</summary>
    public void Time(uint remain) => Run(remain, remain / whole);

    public void SetStep(int step)
    {
        if (step is < 1 or > Steps) return;
        (StepShown, turned, Inner) = (step, Before, StepFrames[step - 1].First);
        Mark(Marks.Step | Marks.Frame);
    }

    public void Stop()
    {
        running = false;
        (came, first, rest) = (Before, HideFrame, GoneFrame);
        Turn(HideFrame);
    }

    /// <summary>The fill stands at <paramref name="share"/> and is empty in <paramref name="ms"/>; more than the whole stays full until it is less.</summary>
    void Run(uint ms, double share)
    {
        (running, left, from, emptyAt) = (ms > 0, ms, share, now() + ms);
        Fill(ms > 0 ? share : 0);
    }
    double left, from;

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        long at = stepped = now();
        if (!Showing) return;
        int frame = Math.Min(rest, first + (int)((at - came) / FrameMs + .1));
        if (frame != Frame) Turn(frame);
        var (_, last) = StepFrames[StepShown - 1];
        int inner = Math.Min(last, StepFrames[StepShown - 1].First + (int)((at - turned) / FrameMs + .1));
        if (inner != Inner) { Inner = inner; Mark(Marks.Frame); }
        if (running)
        {
            double share = Math.Max(0, emptyAt - at) / left;
            Fill(from * share);
            running = share > 0;
        }
        if (Frame == GoneFrame) SetShowing(false);
    }

    void Turn(int frame)
    {
        Frame = frame;
        Mark(Marks.Frame);
    }

    void Fill(double share)
    {
        share = Math.Clamp(share, 0, 1);
        if (share == Share) return;
        Share = share;
        Mark(Marks.Fill);
    }

    void SetShowing(bool on) => clip.visible = Showing = on;

    // it takes no mouse
    protected override void AddHits(AsGraphics g) { }
    public override object At(double x, double y) => null;
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => default;
}
