using Ms2.Ui.Items;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum ChangeJobSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Change, Skill }

/// <summary>The job advancement window (UIChangeJobDialog) on a computer: a band across the darkened screen with the job to come, its film, eight
/// skills to look at and the button that starts its quest. The band comes in once; everything can be pressed from the start.
/// <para>The movie's band keeps 1920 on every screen, so on a small one its way out lies off the edge; this one shrinks to fit.</para></summary>
public sealed class ChangeJobWindow : PlacedWindow
{
    /// <summary>The window is the band less a margin on both sides, where nothing stands but the ground.</summary>
    const double Inset = 24;
    public const double Wide = 1920 - 2 * Inset, High = 875;
    /// <summary>The band's own corner in the window; on a screen of 1920 it lies half a pixel in, as the movie centres it.</summary>
    public const double ContentX = 0.5 - Inset;

    const double SkillX = 190, SkillY = 277, SkillStep = 74, RowStep = 160;
    public const double SkillWide = 69, SkillHigh = 70;
    // the lit edge round the button and round the way out belongs to their pictures
    const double ChangeX = 851, ChangeY = 768, ChangeWide = 218, ChangeHigh = 69;
    const double CloseX = 1808, CloseY = 764, CloseWide = 82, CloseHigh = 84;

    /// <summary>The frames of the movie's entrance: the first one is only a flash of the whole ground, the last one is where it stops.</summary>
    public const int First = 2, Rest = 69;
    const double Fps = 60;
    /// <summary>So long the entrance waits for the job's two large pictures, in seconds.</summary>
    const double Patience = 0.5;

    static readonly PressSounds sounds = PressSounds.Of((ChangeJobSpot.None, "nothing"), (ChangeJobSpot.Body, "the ground"), (ChangeJobSpot.Bar, "no title bar"));

    /// <summary>The corner of a skill's slot on the band.</summary>
    public static (double X, double Y) SkillAt(int place) => (SkillX + place % ChangeJobView.Across * SkillStep, SkillY + place / ChangeJobView.Across * RowStep);

    public ChangeJobView View { get; }
    /// <summary>Whether the canvas has asked for the job's large pictures, and whether they are there. The band comes in with them.</summary>
    public Func<(bool Asked, bool There)> Pictures = static () => (true, true);

    public ChangeJobWindow(ChangeJobView view) : base(0)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = Changed;
        Relay(PlacedMarks.All);
    }

    void Changed()
    {
        if (shows != View.Shows) (shows, Frame, waited, came) = (View.Shows, First, 0, false);
        Relay(PlacedMarks.All);
    }

    int shows;
    double waited;
    bool came;
    /// <summary>The frame of the entrance.</summary>
    public double Frame { get; private set; } = First;

    protected override bool Runs => Frame < Rest;
    protected override void Run(double dt)
    {
        if (!came)
        {
            var (asked, there) = Pictures();
            if (asked) waited += dt;
            came = there || waited >= Patience;
            return;
        }
        Frame = Math.Min(Rest, Frame + dt * Fps);
        Mark(PlacedMarks.Own);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    /// <summary>The dark ground covers the whole screen: nothing behind it is pressed.</summary>
    public override double Around => 8000;
    protected override bool HeldAt(double x, double y) => false;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        foreach (var s in View.Skills)
        {
            var (x, y) = SkillAt(s.Place);
            into.Add((int)ChangeJobSpot.Skill, s.Place, ContentX + x, y, SkillWide, SkillHigh);
        }
        into.Add((int)ChangeJobSpot.Change, 0, ContentX + ChangeX, ChangeY, ChangeWide, ChangeHigh);
        into.Add((int)ChangeJobSpot.Close, 0, ContentX + CloseX, CloseY, CloseWide, CloseHigh);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((ChangeJobSpot)hit.Part)
        {
            case ChangeJobSpot.Change: View.Press(); break;
        }
    }

    public override (int Part, int Index) PadFirst => ((int)ChangeJobSpot.Change, 0);
    public override string PadWord(PlaceHit hit) => (ChangeJobSpot)hit.Part == ChangeJobSpot.Skill ? null : "ok";
}

/// <summary><see cref="ChangeJobWindow"/> in its controller's place.</summary>
public sealed class ChangeJobWindowHost : PlacedWindowHost
{
    public readonly ChangeJobWindow Window;

    public ChangeJobWindowHost(ChangeJobDialogController controller) : this(controller, new ChangeJobWindow(new ChangeJobView())) { }

    ChangeJobWindowHost(ChangeJobDialogController controller, ChangeJobWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;

    protected override void ShowTooltip(in Place at)
    {
        if (at.Part == (int)ChangeJobSpot.Skill && Window.View.TipOfSkill(at.Index) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
