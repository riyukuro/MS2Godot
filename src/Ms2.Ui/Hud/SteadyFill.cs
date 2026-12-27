namespace Ms2.Ui.Hud;

/// <summary>
/// The fill of the duel bar and of the field game's gauge (ours): an even run of <see cref="MoveMs"/> to the new share, after which a
/// trail in a second colour runs the same way. Measured on the running movies of both data sets, frame by frame. Plain values,
/// nothing allocated; <see cref="Step"/> does nothing while the fill rests.
/// </summary>
public sealed class SteadyFill
{
    public const double MoveMs = 100;

    double asked = double.NaN, frontFrom, trailFrom, frontAt, trailAt;
    bool trails, jumped = true;

    double front, trail;

    /// <summary>The shares drawn now, 0 to 1. A share over 1 is run to as it is, so the bar is full before the run ends.</summary>
    public double Front => Math.Min(1, front);
    public double Trail => Math.Min(1, trail);
    /// <summary>The front runs: its edge has a light.</summary>
    public bool Runs { get; private set; }

    /// <summary>It stands at <paramref name="from"/> and nothing was asked for yet: the first share starts a run, the same one too.</summary>
    public SteadyFill(double from = 0) => front = trail = from;

    static double Clamp(double share) => double.IsNaN(share) ? 0 : Math.Max(share, 0);

    /// <summary>Shows <paramref name="share"/> at once; the next <see cref="Step"/> asks for the picture.</summary>
    public void Set(double share)
    {
        asked = share = Clamp(share);
        (front, trail, Runs, trails, jumped) = (share, share, false, false, true);
    }

    /// <summary>Runs to <paramref name="share"/> from what is shown now.</summary>
    public void Go(double share)
    {
        share = Clamp(share);
        if (share == asked) return;
        asked = share;
        (frontFrom, frontAt, Runs, trails) = (front, 0, true, false);
    }

    /// <summary>Lets <paramref name="ms"/> pass; true when something has to be drawn again.</summary>
    public bool Step(double ms)
    {
        bool now = jumped;
        jumped = false;
        if (Runs)
        {
            now = true;
            frontAt += ms;
            front = frontFrom + (asked - frontFrom) * Math.Min(1, frontAt / MoveMs);
            if (frontAt < MoveMs - 1e-6) return true;
            (Runs, trails, trailFrom, trailAt) = (false, true, trail, 0);
        }
        else if (trails)
        {
            now = true;
            trailAt += ms;
            trail = trailFrom + (asked - trailFrom) * Math.Min(1, trailAt / MoveMs);
            trails = trailAt < MoveMs - 1e-6;
        }
        return now;
    }
}
