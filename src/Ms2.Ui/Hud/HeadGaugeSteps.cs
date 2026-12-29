namespace Ms2.Ui.Hud;

/// <summary>
/// What the stamina hexagon shows from frame to frame when no movie runs it: six parts, each a sixth of the whole. A part that got
/// empty fades out, one that got full fades in, and the whole goes away after a second and a half without a change. Frames count from 0
/// and are those of the movie's symbols, which the picture is drawn from.
/// </summary>
public sealed class EpSteps
{
    public const int Parts = 6;
    /// <summary>The frames of a part's four labels, each followed by <see cref="PartRun"/> frames.</summary>
    public const int Consume = 0, Recovery = 10, Normal = 20, Empty = 30, PartRun = 10;
    /// <summary>The whole is there; the frames before let it come, those after <see cref="Leaving"/> go.</summary>
    public const int Full = 9;
    public const int Last = 96;

    readonly int[] parts = new int[Parts];

    /// <summary>The frame of the whole.</summary>
    public int Frame { get; private set; }
    public bool Visible { get; private set; }
    /// <summary>Whether another step changes anything.</summary>
    public bool Running { get; private set; }

    public int Part(int i) => parts[i];

    static int Filled(uint ep, uint max) => max == 0 ? 0 : (int)Math.Min(Parts, (ulong)ep * Parts / max);

    /// <summary>The value went from <paramref name="old"/> to <paramref name="ep"/>.</summary>
    public void Set(uint old, uint ep, uint max)
    {
        int was = Filled(old, max), now = Filled(ep, max);
        for (int i = 0; i < Parts; i++)
            parts[i] = i < now ? i < was ? Normal : Recovery : i < was ? Consume : Empty;
        // it comes softly until it was there once; a change before that starts the coming over
        Frame = came ? Full : 0;
        Visible = Running = true;
    }

    bool came;

    /// <summary>One frame of the movie's time.</summary>
    public void Step()
    {
        if (!Running) return;
        for (int i = 0; i < Parts; i++) if (parts[i] % PartRun < PartRun - 1) parts[i]++;
        if (++Frame == Full) came = true;
        if (Frame < Last) return;
        Visible = Running = false;
    }
}

/// <summary>
/// What a shield gauge shows from frame to frame when no movie runs it: it opens with a flash, flashes again at every change, and
/// fades when the shield is gone. Frames count from 0 and are those of the movie's symbols, which the picture is drawn from.
/// </summary>
public sealed class ShieldSteps
{
    /// <summary>The first frame of the opening, the one it stands at, the first of the going, and the one that shows nothing.</summary>
    public const int Show = 0, Shown = 40, Hide = 41, Gone = 63;
    /// <summary>The gauge without and with the flash of a change, which ends at the last frame.</summary>
    public const int Normal = 0, Defence = 4, Rest = 19;
    /// <summary>The width of the full bar.</summary>
    public const int Whole = 100;

    bool runs, flashes;

    public int Frame { get; private set; }
    public int Gauge { get; private set; }
    public double Bar { get; private set; } = Whole;
    public bool Visible { get; private set; }
    /// <summary>Whether another step changes anything.</summary>
    public bool Running => runs || flashes;

    public void Open(long cur, long max)
    {
        Bar = max == 0 ? 0 : (double)Whole * cur / max;
        (Frame, runs, Visible) = (Show, true, true);
        (Gauge, flashes) = (Defence, true);
    }

    public void Close() => (Frame, runs) = (Hide, true);

    public void Defend(int width)
    {
        Bar = width;
        (Gauge, flashes) = (Defence, true);
    }

    /// <summary>One frame of the movie's time.</summary>
    public void Step()
    {
        if (flashes && ++Gauge == Rest) flashes = false;
        if (!runs) return;
        Frame++;
        if (Frame == Shown) runs = false;
        else if (Frame == Gone) runs = Visible = false;
    }
}

/// <summary>What a taming gauge shows when no movie runs it: nothing in it moves by itself, so it changes only with its calls.</summary>
public sealed class TamingSteps
{
    /// <summary>The width of the full bar, and the frames of the movie's bar from one grade to the next.</summary>
    public const int Whole = 81, Grade = 5, Grades = 4;

    public double Bar { get; private set; } = Whole;
    /// <summary>The frame of the bar's symbol, counted from 0.</summary>
    public int Frame { get; private set; }

    public void Open(long cur, long max, int rank)
    {
        Bar = max == 0 ? 0 : (double)Whole * cur / max;
        if (rank is >= 1 and <= Grades) Frame = (rank - 1) * Grade;
    }

    public void SetWidth(int width) => Bar = width;
}

/// <summary>What the gauge over a tomb shows from frame to frame when no movie runs it: it comes, and at each hit it lights up and gets
/// shorter. Frames count from 0 and are those of the movie's symbol, which the picture is drawn from.</summary>
public sealed class TombSteps
{
    /// <summary>The stages a hit leads to, from the last but one (4) to the empty bar (0).</summary>
    public const int Stages = 5;
    /// <summary>The frame it stands at once it has come, the first one of the first hit, how many each hit has, and the last of all.</summary>
    public const int Rest = 8, FirstHit = 18, HitRun = 15, Last = FirstHit + Stages * HitRun - 1;

    int end;

    public static int FirstOf(int stage) => FirstHit + (Stages - 1 - stage) * HitRun;

    public int Frame { get; private set; }
    /// <summary>Whether another step changes anything.</summary>
    public bool Running => Frame < end;

    public void Start() => (Frame, end) = (0, Rest);

    /// <summary>A stage the movie has no frames for changes nothing.</summary>
    public void Hit(int stage)
    {
        if (stage is < 0 or >= Stages) return;
        Frame = FirstOf(stage);
        end = Frame + HitRun - 1;
    }

    /// <summary>One frame of the movie's time.</summary>
    public void Step() { if (Running) Frame++; }
}
