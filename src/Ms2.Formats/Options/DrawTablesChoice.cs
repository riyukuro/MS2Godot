namespace Ms2.Formats.Options;

/// <summary>
/// Whether a run draws its characters from the engine's shared tables, and what the log says about it. Phones and tablets
/// draw piece by piece whatever their graphics chip can do: the tables were only measured on desktop cards.
/// </summary>
public static class DrawTablesChoice
{
    /// <summary>Asked once at the start: <paramref name="wanted"/> is the setting, <paramref name="mobile"/> a phone or
    /// tablet, <paramref name="device"/> the engine's answer for this graphics card and driver.</summary>
    public static (bool On, string Why) Decide(bool wanted, bool mobile, bool device)
    {
        if (!wanted) return (false, "off in the settings");
        if (mobile) return (false, "off on phones and tablets");
        return device ? (true, "on") : (false, "off, not supported by this graphics device");
    }
}
