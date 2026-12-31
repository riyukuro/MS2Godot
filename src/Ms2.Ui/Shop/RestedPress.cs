namespace Ms2.Ui.Shop;

/// <summary>When a press on a button that pays counts: not before the page and its price were seen, and not as the second of a quick two,
/// the first of which opened the page or picked something on it.</summary>
public sealed class RestedPress
{
    const double Seen = 0.6, Quiet = 0.35, LongestStep = 0.1;
    double unseen, restless;

    /// <summary>The buttons are off: the page or its price has just come, or the last press on them was too early.</summary>
    public bool Waits => unseen > 0 || restless > 0;
    /// <summary>The page came, or shows another price.</summary>
    public void Shown() => (unseen, restless) = (Seen, 0);
    /// <summary>Something else on the page was pressed; whether that press counts.</summary>
    public bool Picked()
    {
        if (unseen > 0) { Meant(); return false; }
        restless = Quiet;
        return true;
    }
    /// <summary>Lets time pass; whether the buttons are on from now. A long frame counts little: nobody saw the page meanwhile, and the
    /// presses made in it come after it.</summary>
    public bool Run(double dt)
    {
        if (!Waits) return false;
        dt = Math.Min(dt, LongestStep);
        (unseen, restless) = (Math.Max(0, unseen - dt), Math.Max(0, restless - dt));
        return !Waits;
    }
    /// <summary>Whether a press counts. One too early keeps the buttons off until the hand rests, so quick presses never pay.</summary>
    public bool Meant()
    {
        if (unseen > 0) unseen = Math.Max(unseen, Quiet);
        else if (restless > 0) restless = Quiet;
        return !Waits;
    }
}
