using System.Runtime.InteropServices;

namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The rules for a press on anything a server drew, one gate for all of it: a button takes none in the first half second after it came,
/// moved or changed or a window over it went, nor from a touch or click that began before that; none goes out while a question, a trade, a purchase or a login of
/// the game is open, or began while one was; and five a second leave the client at most. So no server can put a button under a finger
/// that is already on its way.
/// </summary>
/// <param name="asks">The answer to whether the game asks. Every time here is its <see cref="GameAsks.Seen"/>, the time the player saw.</param>
public sealed class PressGate(GameAsks asks)
{
    public const double Still = GameAsks.Still;
    public const int PerSecond = Net.Packets.ServerBlockLimits.PressesPerSecond;

    readonly Queue<double> sent = new(PerSecond);

    /// <summary>The time a press that begins now has, and a button that is drawn now.</summary>
    public double Now => asks.Seen;

    /// <summary>Whether the choice of a row counts. The rows of a live, sorted table change their places all the time, so a row is no
    /// button: it counts when the press began and ended on the same row, by its id, and the table itself stands as it does since
    /// <paramref name="since"/>. What a row asks for may only be something to read: whoever calls this never lets it act, buy or give
    /// anything.</summary>
    public bool TakeRow(double began, double since, string pressedOn, string releasedOn) =>
        !string.IsNullOrEmpty(pressedOn) && pressedOn == releasedOn && Take(began, since);

    /// <summary>Whether a press that began at <paramref name="began"/> counts on a button that looks as it does since
    /// <paramref name="since"/>. One that does is counted.</summary>
    public bool Take(double began, double since)
    {
        if (!asks.Lets(began) || !(began - since >= Still)) return false;       // so written that a time that is no number is refused
        double now = Now;
        while (sent.Count > 0 && now - sent.Peek() >= 1) sent.Dequeue();
        if (sent.Count >= PerSecond) return false;
        sent.Enqueue(now);
        return true;
    }
}

/// <summary>Since when each button of a server looks as it does now: where it is, what it says, and whether it can be pressed. Whoever
/// draws the buttons tells it after each layout; a button that is not told of is not on the screen and takes no press.</summary>
public sealed class ButtonLooks
{
    public readonly record struct Key(uint Owner, string Part, string Row, string Button);
    /// <summary>A button as the player sees it. <paramref name="Means"/>: what stands around it and says what it does, as its row's title, its
    /// price and its question.</summary>
    public readonly record struct Look(float X, float Y, float Width, float Height, string Text, bool On, string Means = null);
    record struct Seen(Look Look, double Since, int Pass);

    readonly Dictionary<Key, Seen> seen = [];
    int pass;

    /// <summary>Starts telling every button that is on the screen; what is not told of until <see cref="End"/> is gone.</summary>
    public void Begin() => pass++;

    public void Drawn(in Key key, in Look look, double now)
    {
        ref var one = ref CollectionsMarshal.GetValueRefOrAddDefault(seen, key, out bool there);
        if (!there || one.Look != look) (one.Look, one.Since) = (look, now);
        one.Pass = pass;
    }

    public void End()
    {
        foreach (var (key, one) in seen)
            if (one.Pass != pass) seen.Remove(key);     // allowed while a dictionary is walked
    }

    public void Clear() => seen.Clear();

    /// <summary>The time the button came, moved or changed last; one that is not on the screen has none that a press could be after.</summary>
    public double Since(in Key key) => seen.TryGetValue(key, out var one) ? one.Since : double.PositiveInfinity;
}
