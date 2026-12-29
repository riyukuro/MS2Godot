namespace Ms2.Ui.Hud;

/// <summary>
/// The rule of the float game (uifishingfloatdialog), measured on the running movie of both versions and checked against recorded runs:
/// the float sinks faster and faster, the held key lifts it, and after the release it slows down for 200 ms before it sinks again.
/// Heights grow downwards. The rule steps in the movie's own 60 frames a second and goes by the clock it is given, so the same presses at the
/// same times end the same way at any frame rate of the display.
/// </summary>
public sealed class FloatGame
{
    public const int FramesPerSecond = 60;
    /// <summary>The float moves every 20 ms: in thirds of a millisecond a frame has 50 and a move 60.</summary>
    const int FrameTime = 50, MoveTime = 60;
    const int SlowMoves = 10;
    const double Top = 8.65, Bottom = 153.35, Ramp = .02;
    const double SinkFirst = 1, LiftFirst = .6, LiftMore = 6;
    /// <summary>How much faster the float sinks at last, by the fish's size class.</summary>
    static readonly double[] SinkMore = { 2, 6, 10, 14 };
    /// <summary>A display that stood still longer than this goes on where it stopped: nobody can play what is not shown.</summary>
    public const double LongestStep = .25;
    /// <summary>The same before the first frame: the picture that makes the window is a long one, and a large fish leaves less than a second.</summary>
    public const double FirstStep = .05;
    public const int MostSize = 3, MostRank = 4;
    const double GoalTop = 70, GoalHigh = 56, GoalPerRank = 5, FloatMiddle = 14.35;

    enum Way { Sinks, Rises, Slows }

    readonly double sinkMore;
    Way way;
    int frames, moves, sunk, risen, released = -1;
    double speed, slowed, start = double.NaN, last;

    public FloatGame(int sizeClass, int rank)
    {
        sinkMore = SinkMore[Math.Clamp(sizeClass, 0, MostSize)];
        double less = GoalPerRank * Math.Clamp(rank, 0, MostRank);
        (GoalY, GoalHeight) = (GoalTop + less, GoalHigh - 2 * less);
    }

    /// <summary>Where the goal stands in the window, and how high it is: less for a fish of a higher rank.</summary>
    public double GoalY { get; }
    public double GoalHeight { get; }
    /// <summary>How far the float is under the place it starts at.</summary>
    public double Y { get; private set; }
    /// <summary>The middle of the float is in the goal: the fish is caught when the time ends now (the movie's getResult).</summary>
    public bool InGoal { get; private set; }
    /// <summary>The float touched the bottom: the game is over.</summary>
    public bool Lost { get; private set; }
    /// <summary>The frames played.</summary>
    public int Frames => frames;

    /// <summary>The float came into the goal (true) or left it.</summary>
    public Action<bool> Crossed;
    public Action Ended;

    /// <summary>The key goes down at this time (seconds of any clock, the same for all calls).</summary>
    public void Press(double at)
    {
        Advance(at);
        if (way == Way.Sinks) risen = 0;
        (way, released) = (Way.Rises, -1);
    }

    public void Release(double at)
    {
        Advance(at);
        if (way != Way.Rises || released >= 0) return;
        (released, slowed) = (frames, speed);
    }

    /// <summary>Plays the frames up to this time.</summary>
    public void Advance(double now)
    {
        if (double.IsNaN(start)) (start, last) = (now, now);
        double most = frames == 0 ? FirstStep : LongestStep;
        if (now - last > most) start += now - last - most;
        last = Math.Max(last, now);
        int due = (int)Math.Floor((now - start) * FramesPerSecond + 1e-6);
        while (frames < due && !Lost) Frame();
    }

    void Frame()
    {
        int slow = released < 0 ? 0 : (frames - released) * FrameTime / MoveTime;
        if (slow >= SlowMoves) (way, sunk, released) = (Way.Sinks, 0, -1);
        else if (slow >= 1) way = Way.Slows;
        frames++;
        for (int due = frames * FrameTime / MoveTime; moves < due && !Lost; moves++) Move(slow);
        bool now = Y + FloatMiddle > GoalY && Y + FloatMiddle < GoalY + GoalHeight;
        if (now != InGoal) { InGoal = now; Crossed?.Invoke(now); }
        if (Lost) Ended?.Invoke();
    }

    static double Grown(int n) => Math.Min(1, n * Ramp) * Math.Min(1, n * Ramp);

    void Move(int slow)
    {
        speed = way switch
        {
            Way.Sinks => SinkFirst + sinkMore * Grown(++sunk),
            Way.Rises => -(LiftFirst + LiftMore * Grown(++risen)),
            _ => slowed * (1 - (double)slow / SlowMoves),
        };
        double to = Y + speed;
        if (to > Bottom) Lost = true;
        else if (speed >= 0 || to >= Top) Y = to;
    }
}
