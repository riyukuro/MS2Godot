using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>A notice over the field that plays by the movie's own frames and takes no press (ours): the banners of an alliance, of a mass
/// event, and what introduces a round. Its canvas draws <see cref="Frame"/>; while there is none (-1) nothing runs and nothing shows.</summary>
public abstract class NativeShow : NativeHudPart
{
    protected readonly Func<uint> Now;
    NoticeClock clock;

    protected NativeShow(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (Now, clock) = (now, new NoticeClock(now()));
        Root.visible = false;
    }

    /// <summary>The frame of the movie it shows, -1 for none.</summary>
    public int Frame { get; protected set; } = -1;

    /// <summary>Whether something of it is on the screen. Its canvas and its pictures are only made for the first time it is.</summary>
    protected void Shows(bool shows) { if (Root.visible != shows) Root.visible = shows; }

    /// <summary>The frames of what begins now count from now on.</summary>
    protected void Begin(int frame = 0)
    {
        Frame = frame;
        clock.Rest(Now());
        MarkAll();
    }

    /// <summary>A frame of the display. One that nobody sees (a cut scene, a loading screen) does not run on when
    /// <paramref name="seen"/> is false.</summary>
    public void Step(bool seen = true)
    {
        if (!seen) { clock.Rest(Now()); return; }
        for (int n = clock.Frames(Now()); n > 0; n--) Turn();
    }

    /// <summary>One frame of the movie.</summary>
    protected abstract void Turn();

    bool anew;
    public override void MarkAll() { anew = true; Mark(); }
    /// <summary>What it says is to be written again (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    protected override void AddHits(AsGraphics g) { }
    public override object At(double x, double y) => null;
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => default;
}
