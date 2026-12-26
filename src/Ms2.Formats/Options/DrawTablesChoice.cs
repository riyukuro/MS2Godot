namespace Ms2.Formats.Options;

/// <summary>
/// Whether a run draws its characters from the engine's shared tables, and what the log says about it. Phones and tablets
/// draw piece by piece whatever their graphics chip can do: the tables were only measured on desktop cards.
/// </summary>
public static class DrawTablesChoice
{
    /// <summary>When characters are drawn from the tables: never, while many are in view (<see cref="CrowdSwitch"/>), or always
    /// (the checks).</summary>
    public enum Mode { Off, Crowds, Always }

    /// <summary>MS2_DRAW_TABLES: 0 never, 1 always, 2 for crowds. Anything else leaves it to the setting.</summary>
    public static Mode? FromText(string text) => text switch { "0" => Mode.Off, "1" => Mode.Always, "2" => Mode.Crowds, _ => null };

    /// <summary>Asked once at the start: <paramref name="wanted"/> is the setting, <paramref name="mobile"/> a phone or
    /// tablet, <paramref name="device"/> the engine's answer for this graphics card and driver.</summary>
    public static (Mode Mode, string Why) Decide(Mode wanted, bool mobile, bool device)
    {
        if (wanted == Mode.Off) return (Mode.Off, "off in the settings");
        if (mobile) return (Mode.Off, "off on phones and tablets");
        if (!device) return (Mode.Off, "off, not supported by this graphics device");
        return (wanted, wanted == Mode.Always ? "always on" : $"on from {CrowdSwitch.From} players in view");
    }
}

/// <summary>
/// Turns the shared tables on for a crowd and off again without one. They take work off the processor, which many characters
/// need, and cost the graphics card a little for each of them, so a few characters are drawn faster without. On at once; off only
/// after the crowd was small for a while, so that a turn of the camera or players who come and go do not flip it.
/// </summary>
public sealed class CrowdSwitch
{
    /// <summary>On from this many players in view, off below <see cref="Until"/> of them for <see cref="Calm"/> seconds.</summary>
    public const int From = 40, Until = 30;
    public const double Calm = 5;

    double small;

    public bool On { get; private set; }

    /// <summary><paramref name="inView"/> players in view, <paramref name="seconds"/> after the last call; whether the tables are on.</summary>
    public bool Step(int inView, double seconds)
    {
        if (inView >= From) On = true;
        if (inView >= Until) small = 0;
        else if ((small += seconds) >= Calm) On = false;
        return On;
    }
}
