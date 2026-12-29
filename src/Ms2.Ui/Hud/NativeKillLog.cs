using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The counts and the last kills of a survival round as the engine draws them.</summary>
public sealed class NativeKillLog : NativeShownPart
{
    public const int Most = 5;
    /// <summary>What the original takes, by which it is placed.</summary>
    public static readonly RectD Room = new(-55, -46, 481, 181);
    /// <summary>A kill count the server does not know.</summary>
    const int NoCount = 65535;

    public readonly record struct Kill(string By, string Whom, bool Own);
    readonly List<Kill> kills = new(Most + 1);

    public NativeKillLog(UiHost host, object clip) : base(host, clip) { }
    public static NativePartHost NewHost(UiController c) => HostOf(c, Room);

    /// <summary>The last ones, the newest first.</summary>
    public IReadOnlyList<Kill> Kills => kills;
    public int Alive { get; private set; }
    public int Own { get; private set; }
    public int Watchers { get; private set; }
    /// <summary>The player's own kills and the number of those who watch are shown.</summary>
    public bool ShowsOwn { get; private set; } = true;

    public void Add(string by, string whom, bool own)
    {
        kills.Insert(0, new(by, whom, own));
        if (kills.Count > Most) kills.RemoveAt(Most);
        Mark();
    }

    public void Count(int alive, int own)
    {
        if (own >= NoCount) own = Own;
        if (alive == Alive && own == Own) return;
        (Alive, Own) = (alive, own);
        Mark();
    }

    public void Watched(int by) { if (by == Watchers) return; Watchers = by; Mark(); }
    public void ShowOwn(bool on) { if (on == ShowsOwn) return; ShowsOwn = on; Mark(); }
}
