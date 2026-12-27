using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The bar of the room timer (uitimergaugedialog) as the engine draws it: the time that has passed, and an icon at each lap,
/// which shines while its time comes near.</summary>
public sealed class NativeTimerGauge : NativeShownPart
{
    public sealed class Lap
    {
        public double X { get; internal set; }
        public bool Near { get; internal set; }
    }

    /// <summary>The frames in which the bar comes in from above (the movie's, 60 a second).</summary>
    public const int ComeFrames = 10;
    /// <summary>What the window takes, in its own space: the bar with the icons at its two ends.</summary>
    public static readonly RectD Room = new(-23, -26, 723, 52);
    const double Step = 1.0 / 60;

    readonly List<Lap> laps = new();
    double time;

    public NativeTimerGauge(UiHost host, object clip) : base(host, clip) { }

    /// <summary>How much of the bar is full, 0 to 1.</summary>
    public double Share { get; private set; }
    public IReadOnlyList<Lap> Laps => laps;
    public int Frame { get; private set; }
    public bool Moving => Frame < ComeFrames - 1;

    public void SetValue(int passed, int whole)
    {
        double share = whole <= 0 ? 0 : Math.Clamp((double)passed / whole, 0, 1);
        if (share == Share) return;
        Share = share;
        Mark();
    }

    public Lap AddLap()
    {
        var lap = new Lap();
        laps.Add(lap);
        Mark();
        return lap;
    }

    public void Place(Lap lap, double x)
    {
        if (lap.X == x) return;
        lap.X = x;
        Mark();
    }

    public void Light(Lap lap, bool near)
    {
        if (lap.Near == near) return;
        lap.Near = near;
        Mark();
    }

    public void Advance(double dt)
    {
        for (time = Math.Min(time + dt, 1); time >= Step - 1e-9 && Moving; time -= Step) Frame++;
    }

    public static NativePartHost NewHost(UiController c) => HostOf(c, Room);
}
