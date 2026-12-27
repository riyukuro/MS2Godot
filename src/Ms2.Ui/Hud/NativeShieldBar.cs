using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The shield bar without its movie (ours): how much of the target's shield is left, its time, the skill that breaks it, and the light
/// over the whole screen while it holds. It grows in, glows from the last seconds on (<see cref="Impend"/>) and breaks when the time
/// runs out with shield left. Places and times are measured on the running movies of both data sets, frame by frame.
/// </summary>
public sealed class NativeShieldBar : NativeHudPart
{
    public const double Width = 608, Height = 68;
    /// <summary>The size of its letters.</summary>
    public const double Letters = 20;
    const double StageW = 1920, StageH = 1080;
    const double FrameMs = 1000.0 / 60;
    /// <summary>The frames of the bar's timeline where its glow starts and where it breaks, and its last one. The glow begins anew on the frame before the break, which never shows.</summary>
    public const int GlowFrame = 5, BreakFrame = 65, LastFrame = 122;
    /// <summary>The frames it needs to grow in, and the round of the light over the screen.</summary>
    public const int GrownFrame = 9, LightFrames = 40;

    [Flags]
    public enum Marks { None = 0, Share = 1, Hp = 2, Time = 4, Slot = 8, Clock = 16, Frame = 32, All = 63 }

    double shownMs, phaseMs, slotMs;
    int phase, clockStep = -1;

    /// <summary>How much of the shield is left, 0 to 1.</summary>
    public double Share { get; private set; }
    public LiveText Hp { get; } = new(24);
    public LiveText Time { get; } = new(8);
    /// <summary>The skill's icon and marks, and its cooldown as it stood when the bar came.</summary>
    public BagSlotLook Look { get; } = new();
    public string Key { get; private set; } = "";
    public bool Gray { get; private set; }
    public float CooldownLeft => Look.Remain <= 0 ? 0 : Math.Max(0, Look.Remain - (float)(slotMs / 1000));
    /// <summary>The frame of the bar's own timeline, of its growing in and of the light.</summary>
    public int Frame { get; private set; }
    public int Grown { get; private set; }
    public int Light { get; private set; }
    /// <summary>The bar breaks: neither its texts nor the light show then.</summary>
    public bool Breaks => phase == BreakFrame;
    public Marks Marked { get; private set; } = Marks.All;
    /// <summary>The broken bar has gone.</summary>
    public Action Gone;

    protected override int TooltipId => -35;

    public static NativePartHost NewHost(LapenshardShieldBarController c)
    {
        var host = new NativePartHost(c, StageW, StageH);
        host.SetArea(new RectD(0, 0, Width, Height));
        return host;
    }

    public NativeShieldBar(UiHost host) : base(host, host.Entity) => HitsChanged();

    /// <summary>Another shield: the bar whole again. It grows in only once.</summary>
    public void Open(List<(string Name, object Value)> slot)
    {
        (slotMs, phaseMs, phase, clockStep, Frame) = (0, 0, 0, -1, 0);
        Look.Read(slot);
        Key = BagSlotLook.Text(slot, "shortcutKey") ?? "";
        Gray = BagSlotLook.On(slot, "grayColor");
        MarkAll();
    }

    public void Set(long shield, long most, ReadOnlySpan<char> time)
    {
        double share = most <= 0 ? 0 : Math.Clamp((double)shield / most, 0, 1);
        if (share != Share) { Share = share; Mark(Marks.Share); }
        Span<char> to = stackalloc char[24];
        shield.TryFormat(to, out int n, default, System.Globalization.CultureInfo.InvariantCulture);
        if (Hp.Set(to[..n])) Mark(Marks.Hp);
        if (Time.Set(time)) Mark(Marks.Time);
    }

    /// <summary>The time is about to run out: the bar glows.</summary>
    public void Impend() => Turn(GlowFrame);

    /// <summary>The end: with shield left the bar breaks and says when it has gone, an empty one goes at once.</summary>
    public void End(long shield)
    {
        if (shield <= 0) { Gone?.Invoke(); return; }
        Share = 1;                  // it is a whole bar that breaks, as in the movie
        Mark(Marks.Share);
        Turn(BreakFrame);
    }

    void Turn(int to)
    {
        (phase, phaseMs, Frame) = (to, 0, to);
        Mark(Marks.Frame | Marks.Hp | Marks.Time);
    }

    public void Step(double ms)
    {
        shownMs += ms;
        phaseMs += ms;
        slotMs += ms;
        int all = (int)(shownMs / FrameMs + .1), of = (int)(phaseMs / FrameMs + .1);
        int grown = Math.Min(all, GrownFrame), light = all % LightFrames;
        int frame = phase switch { GlowFrame => GlowFrame + of % (BreakFrame - 1 - GlowFrame), BreakFrame => Math.Min(LastFrame, BreakFrame + of), _ => 0 };
        if (grown != Grown || light != Light && !Breaks || frame != Frame) Mark(Marks.Frame);
        (Grown, Light, Frame) = (grown, light, frame);
        if (Look.Remain > 0 && Look.Total > 0)
        {
            int step = CooldownLeft <= 0 ? 0 : 1 + (int)(CooldownLeft * 10);
            if (step != clockStep) { clockStep = step; Mark(Marks.Clock); }
        }
        if (Breaks && Frame == LastFrame) Gone?.Invoke();
    }

    void Mark(Marks what) { Marked |= what; Mark(); }
    public override void MarkAll() => Mark(Marks.All);
    public Marks TakeMarks() { var m = Marked; Marked = Marks.None; return m; }

    protected override void AddHits(AsGraphics g) => g.drawRect(0, 0, Width, Height);
    public override object At(double x, double y) => null;
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => default;
}
