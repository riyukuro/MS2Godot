namespace Ms2.Ui.Hud;

/// <summary>For a button that pays: a press belongs to what shows, and is not the second of a quick two, the first of which opened the page.</summary>
public sealed class SeenFirst
{
    const double Seen = 0.6, Quiet = 0.35, LongestStep = 0.1;
    double unseen, restless;

    /// <summary>What the button is for has just come.</summary>
    public void Come() => (unseen, restless) = (Seen, 0);
    /// <summary>It has just been changed by a press.</summary>
    public void Rest() => restless = Quiet;
    public bool Unseen => unseen > 0;
    /// <summary>The button is off: what it is for has just come or changed, or the last press on it was too early.</summary>
    public bool Waits => unseen > 0 || restless > 0;

    /// <summary>Lets time pass; whether the button is on from now. A long frame counts little: nobody saw the page meanwhile, and the
    /// presses made in it come after it.</summary>
    public bool Pass(double dt)
    {
        if (!Waits) return false;
        dt = Math.Min(dt, LongestStep);
        (unseen, restless) = (Math.Max(0, unseen - dt), Math.Max(0, restless - dt));
        return !Waits;
    }

    /// <summary>Whether a press counts. One too early keeps the button off until the hand rests, so quick presses never pay.</summary>
    public bool Meant()
    {
        if (unseen > 0) unseen = Math.Max(unseen, Quiet);
        else if (restless > 0) restless = Quiet;
        return !Waits;
    }
}
