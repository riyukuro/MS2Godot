namespace Ms2.Ui.Hud;

/// <summary>
/// A fight counted by somebody else than the client's own records. A damage meter that has one (<see cref="PartyDpsController.Elsewhere"/>,
/// <see cref="IndividualDpsController.Elsewhere"/>) shows it while there is a count, and its own records otherwise; a meter without one is
/// the client's own in everything.
/// </summary>
public abstract class MeterCount
{
    /// <summary>A name as the meter may show it (<see cref="UiController.ShownName"/>), and whether it is the player's own.</summary>
    public Func<string, bool, string> ShownName = static (name, _) => name ?? "";

    /// <summary>Writes the count into the meter, every 100 ms; false when there is none.</summary>
    public abstract bool Fill(NativeDamageMeter meter);

    /// <summary>A button of the meter by the name of its callback; true when the count took it.</summary>
    public abstract bool Press(string name);

    /// <summary>What the party is told: the name of the value, who has how much of it, and the time.</summary>
    public abstract (string Value, IReadOnlyList<(string Name, string Text)> Rows, string Time) Notice();
}
