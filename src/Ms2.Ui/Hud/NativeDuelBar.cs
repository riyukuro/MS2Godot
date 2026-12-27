using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The duel bar without its movie (ours): the player at the left, the npc at the right with its HP cut into bars, the time between them
/// and the npc's effects under its bar. <see cref="NpcDuelHpBarController"/> says the values every frame; what reads the same is not
/// drawn again, and a change of the HP makes nothing. Places and times are measured on the running movie of both data sets.
/// </summary>
public sealed class NativeDuelBar : NativeHudPart
{
    public const double Width = 1024, Height = 96;
    /// <summary>The foot of the npc's harmful effects, the lower of the two rows that hang under the bar.</summary>
    public const double IconsFoot = 0x69 + 42;
    /// <summary>The size of its names.</summary>
    public const double Letters = 20;
    const double StageW = 1920, StageH = 1080;
    /// <summary>The time's digits, and the frames one needs to turn into the next.</summary>
    public const int Digits = 4, TurnFrames = 20;
    /// <summary>The time has its warning look from this many seconds on, while there are any.</summary>
    const int BusyFrom = 10;
    const double FrameMs = 1000.0 / 60;

    /// <summary>The colours the npc's bars have, and which one a bar has, from the last one up.</summary>
    public const int Steps = 5;
    public static int StepOf(int number) => (number - 1) % Steps + 1;

    [Flags]
    public enum Marks { None = 0, Left = 1, Right = 2, Texts = 4, Bars = 8, Time = 16, Pictures = 32, All = 63 }

    /// <summary>A digit of the time: what it reads, what it read, and the frame of its turn (0 at rest).</summary>
    public sealed class Digit
    {
        public char Now { get; internal set; } = '0';
        public char Was { get; internal set; } = '0';
        public int Frame { get; internal set; }
        internal double At;
        internal bool Turns;
    }

    readonly Digit[] digits = new Digit[Digits];
    bool timed;

    public SteadyFill Left { get; } = new(1);
    public SteadyFill Right { get; } = new();
    public string LeftName { get; private set; } = "";
    /// <summary>The npc's name and race, with markup.</summary>
    public string RightName { get; private set; } = "";
    public int Job { get; private set; }
    public int Level { get; private set; }
    public string LeftPicture { get; private set; } = "";
    public string RightPicture { get; private set; } = "";
    /// <summary>Which of the npc's bars is shown, and what is written of it (nothing for the last one).</summary>
    public int Bar { get; private set; }
    public string BarText { get; private set; } = "";
    public IReadOnlyList<Digit> Time => digits;
    public bool Busy { get; private set; }
    public BuffStrip Strip { get; }
    public Marks Marked { get; private set; } = Marks.All;

    protected override int TooltipId => -33;

    public static NativePartHost NewHost(NpcDuelHpBarController c)
    {
        var host = new NativePartHost(c, StageW, StageH);
        host.SetArea(new RectD(0, 0, Width, Height));
        return host;
    }

    public NativeDuelBar(UiHost host) : base(host, host.Entity)
    {
        for (int i = 0; i < Digits; i++) digits[i] = new Digit();
        Right.Set(1);
        Strip = new BuffStrip(host, host.Entity, -34);
        HitsChanged();
    }

    public void SetLeft(string name, int job, string picture)
    {
        Rename(name);
        if (job != Job) { Job = job; Mark(Marks.Texts); }
        if ((picture ??= "") != LeftPicture) { LeftPicture = picture; Mark(Marks.Pictures); }
    }

    public void Rename(string name)
    {
        if ((name ??= "") == LeftName) return;
        LeftName = name;
        Mark(Marks.Texts);
    }

    public void SetRight(string name, int level, string picture)
    {
        if ((name ??= "") != RightName || level != Level) { (RightName, Level) = (name, level); Mark(Marks.Texts); }
        if ((picture ??= "") != RightPicture) { RightPicture = picture; Mark(Marks.Pictures); }
    }

    public void SetLeftHp(double share) => Left.Go(share);

    /// <summary>The npc's HP in its bar number <paramref name="bar"/>; another bar is shown at once.</summary>
    public void SetRightHp(double share, int bar, Func<int, string> text)
    {
        if (bar == Bar) { Right.Go(share); return; }
        Bar = bar;
        BarText = bar > 1 ? text(bar) : "";
        Right.Set(share);
        Mark(Marks.Bars);
    }

    /// <summary>The time left. The first one stands there at once, from then on a digit that changes turns.</summary>
    public void SetTime(int minutes, int seconds)
    {
        Set(0, minutes / 10 % 10);
        Set(1, minutes % 10);
        Set(2, seconds / 10);
        Set(3, seconds % 10);
        timed = true;
        bool busy = minutes == 0 && seconds is > 0 and <= BusyFrom;
        if (busy == Busy) return;
        Busy = busy;
        Mark(Marks.Time);
    }

    void Set(int at, int number)
    {
        var d = digits[at];
        char now = (char)('0' + number);
        if (now == d.Now) return;
        (d.Was, d.Now, d.At, d.Turns, d.Frame) = (timed ? d.Now : now, now, 0, timed, 0);
        Mark(Marks.Time);
    }

    public void Step(double ms)
    {
        if (Left.Step(ms)) Mark(Marks.Left);
        if (Right.Step(ms)) Mark(Marks.Right);
        foreach (var d in digits)
        {
            if (!d.Turns) continue;
            d.At += ms;
            int frame = 1 + (int)(d.At / FrameMs + .1);
            d.Turns = frame < TurnFrames;
            d.Frame = d.Turns ? frame : 0;
            Mark(Marks.Time);
        }
    }

    void Mark(Marks what) { Marked |= what; Mark(); }
    public override void MarkAll() => Mark(Marks.All);
    public Marks TakeMarks() { var m = Marked; Marked = Marks.None; return m; }

    protected override void AddHits(AsGraphics g) => g.drawRect(0, 0, Width, Height);
    public override object At(double x, double y) => null;
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => default;
}
