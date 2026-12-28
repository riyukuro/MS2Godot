namespace Ms2.Formats.Cache;

/// <summary>
/// When something switched on and off many times over (a full-screen render target a skill's effect needs for a few tenths
/// of a second) gives back what it holds: not at each switch off, but once it has been off for <c>seconds</c> in a row. The
/// caller counts the time with its own frames (<see cref="Tick"/>), and only while <see cref="Waiting"/>.
/// </summary>
public sealed class IdleHold(double seconds)
{
    double left;

    /// <summary>Off, with what it holds still held.</summary>
    public bool Waiting { get; private set; }

    /// <summary>In use (again): nothing is given back.</summary>
    public void Use() => Waiting = false;

    /// <summary>Off from now on: the time starts over.</summary>
    public void Rest()
    {
        Waiting = true;
        left = seconds;
    }

    /// <summary>A frame of <paramref name="delta"/> seconds passed: true once, when the time is up and what is held is to be
    /// given back.</summary>
    public bool Tick(double delta)
    {
        if (!Waiting || (left -= delta) > 0) return false;
        Waiting = false;
        return true;
    }
}
