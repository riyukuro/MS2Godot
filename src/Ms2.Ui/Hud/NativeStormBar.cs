using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The storm's bar as the engine draws it: how far the storm has come on its way to the next circle, how far the player still is from
/// that circle, and the time until the storm moves.</summary>
public sealed class NativeStormBar : NativeShownPart
{
    public static readonly RectD Room = new(0, 0, 369, 71);
    readonly Func<double> now;
    double until;
    bool runs;

    public NativeStormBar(UiHost host, object clip, Func<double> now) : base(host, clip) => this.now = now;
    public static NativePartHost NewHost(UiController c) => HostOf(c, Room);

    /// <summary>The part of its way the storm has behind it; null before the first circle came.</summary>
    public double? Way { get; private set; }
    /// <summary>How far the player is outside the next circle; 0 inside.</summary>
    public int Outside { get; private set; }
    /// <summary>The seconds left, the last one shown as 0; null when the time is over.</summary>
    public int? Left { get; private set; } = 0;

    /// <summary>The distance the storm goes, and what of it lies inside the next circle's radius: the mark stands where the original has it.</summary>
    public void Show(int outside, int radius, int distance)
    {
        double way = distance > 0 ? Math.Clamp((distance - radius) / (double)distance, 0, 1) : Way ?? 1;
        if (way == Way && outside == Outside) return;
        (Way, Outside) = (way, outside);
        Mark();
    }

    public void Count(int seconds)
    {
        (until, runs) = (now() + seconds, true);
        Left = null;      // drawn anew: the same number may have another colour now
        Set(seconds);
    }

    /// <summary>Per frame: the seconds go on by the clock.</summary>
    public void Tick()
    {
        if (!runs) return;
        double left = until - now();
        runs = left > -1;
        Set(runs ? (int)Math.Ceiling(left) : null);
    }

    const int Last = 10;
    /// <summary>The time counts and is nearly over: it has another colour then.</summary>
    public bool Ending => runs && Left <= Last;

    void Set(int? to)
    {
        if (to == Left) return;
        Left = to;
        Mark();
    }
}
