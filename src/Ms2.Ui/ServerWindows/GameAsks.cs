namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The one answer to "does the game itself ask the player something": a message box of the game, a trade, a shop, a market, a payment or a
/// password is on the screen. While it is, and for the half second after, nothing a server drew takes a press, whether it was there
/// before or comes now; nor in the half second after any window went that may have lain over it. Whatever draws for a server asks here, so
/// that all of it keeps the same rule.
/// </summary>
/// <remarks>It counts its own time, the one the player saw: a frame that took long counts as a tenth of a second, and one that was not
/// drawn as nothing. Otherwise a standstill would make a button old before it is first seen. The main thread's only.</remarks>
public sealed class GameAsks
{
    /// <summary>So long nothing is pressed after something came, moved, changed or went.</summary>
    public const double Still = 0.5;
    /// <summary>The most one frame counts.</summary>
    public const double MostAFrame = 0.1;

    static readonly Func<bool> Nowhere = static () => true;     // above Game, which starts with it
    static readonly Func<bool> NoneWent = static () => false;

    /// <summary>The game's own.</summary>
    public static GameAsks Game { get; } = new();

    Func<bool> open = Nowhere, went = NoneWent;
    double frameAt = double.NaN;
    double askedAt = double.NegativeInfinity, wentAt = double.NegativeInfinity;

    /// <summary>Whether the game asks at this moment. Without a screen that could say so (null) it counts as asking.</summary>
    public Func<bool> Open { get => open; set => open = value ?? Nowhere; }

    /// <summary>Whether a window went since this was last asked (<see cref="OwnWindows"/>): whatever lay under it takes no press in the half
    /// second after, for the player aimed at the window.</summary>
    public Func<bool> Went { get => went; set => went = value ?? NoneWent; }

    /// <summary>The time the player saw, in seconds: when something came or a press began is told in it.</summary>
    public double Seen { get; private set; }

    /// <summary>The game asks now.</summary>
    public bool Now
    {
        get
        {
            if (!open()) return false;
            askedAt = Seen;
            return true;
        }
    }

    /// <summary>Once a frame, before anything of a server is drawn or pressed in it.</summary>
    /// <param name="clock">The real time in seconds.</param>
    /// <param name="drawn">A picture went to the screen since the last call.</param>
    public void Frame(double clock, bool drawn = true)
    {
        double took = clock - frameAt;
        frameAt = clock;
        if (drawn && took > 0) Seen += Math.Min(took, MostAFrame);      // the first one took no time
        _ = Now;
        Look();
    }

    void Look()
    {
        if (went()) wentAt = Seen;
    }

    /// <summary>A press that began at <paramref name="began"/> may count: the game did not ask then, nor in the half second before, nor since;
    /// and no window went in that time.</summary>
    public bool Lets(double began)
    {
        Look();
        return !Now && began <= Seen && began - askedAt >= Still && began - wentAt >= Still;      // so written that a time that is no number is refused
    }

    /// <summary>The same for a press that begins now.</summary>
    public bool Quiet => Lets(Seen);
}
