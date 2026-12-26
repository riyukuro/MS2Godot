using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The field game's gauge without its movie (ours): a title or none, how far the points are and the percent. The controller says all of
/// it (<see cref="ShadowExpeditionBossBarController"/>); a canvas draws it, and only what changed.
/// </summary>
public sealed class NativeScoreGauge : NativeHudPart
{
    /// <summary>The movie's room, whichever of its two gauges it shows: it is centred by it.</summary>
    public const double Width = 324, Height = 57;
    /// <summary>The size of its smallest letters.</summary>
    public const double Letters = 14;
    const double StageW = 1920, StageH = 1080;

    [Flags]
    public enum Marks { None = 0, Fill = 1, Texts = 2, All = 3 }

    public string Title { get; }
    /// <summary>The gauge with a title has another plate, and stands further to the left.</summary>
    public bool Titled => Title.Length > 0;
    public string Percent { get; private set; } = "";
    public SteadyFill Fill { get; } = new();
    public Marks Marked { get; private set; } = Marks.All;

    protected override int TooltipId => -22;

    public static NativePartHost NewHost(UiController c)
    {
        var host = new NativePartHost(c, StageW, StageH);
        host.SetArea(new RectD(0, 0, Width, Height));
        return host;
    }

    public NativeScoreGauge(UiHost host, string title) : base(host, host.Entity)
    {
        Title = title;
        Fill.Set(1);        // it comes full and runs to where it is
        HitsChanged();
    }

    public void Show(double share, string percent)
    {
        Fill.Go(share);
        if (percent == Percent) return;
        Percent = percent;
        Mark(Marks.Texts);
    }

    public void Step(double ms) { if (Fill.Step(ms)) Mark(Marks.Fill); }

    void Mark(Marks what) { Marked |= what; Mark(); }
    public override void MarkAll() => Mark(Marks.All);
    public Marks TakeMarks() { var m = Marked; Marked = Marks.None; return m; }

    protected override void AddHits(AsGraphics g) => g.drawRect(0, 0, Width, Height);
    public override object At(double x, double y) => null;
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => default;
}
