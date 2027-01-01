using Ms2.Ui.Items;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum JobChangeSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Skill }

/// <summary>The preview of a job for a mouse, in the places of the original's: the job left, its picture in the middle, its film and its
/// skills right. It has no close button and nothing drags it: it belongs to the talk below it.</summary>
public sealed class JobChangeWindow : PlacedWindow
{
    public const double Wide = 1380, High = 629, SkillX = 943, SkillY = 327, SkillStepX = 203, SkillStepY = 67, SkillWide = 203, SkillHigh = 68,
        FilmX = 955, FilmY = 36, FilmWide = 382, FilmHigh = 238;
    /// <summary>How many skills it has room for.</summary>
    public const int Places = 8;

    static readonly PressSounds sounds = PressSounds.Of(
        (JobChangeSpot.None, "nothing"), (JobChangeSpot.Body, "the panel"), (JobChangeSpot.Bar, "no title bar"), (JobChangeSpot.Skill, "a skill, to look at"));

    public JobChangeView View { get; }

    public JobChangeWindow(JobChangeView view) : base(0)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () => Relay(PlacedMarks.All);
        Relay(PlacedMarks.All);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    protected override bool HeldAt(double x, double y) => false;
    public override PressSounds Sounds => sounds;

    public static (double X, double Y) SkillAt(int place) => (SkillX + place % 2 * SkillStepX, SkillY + place / 2 * SkillStepY);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        foreach (var s in View.Skills)
        {
            if (s.Place >= Places) continue;
            var (x, y) = SkillAt(s.Place);
            into.Add((int)JobChangeSpot.Skill, s.Place, x, y, SkillWide, SkillHigh, 0, false, FingerHit.Target, true);
        }
    }

    protected override void Click(PlaceHit hit, bool shift) { }

    public override (int Part, int Index) PadFirst => View.Skills.Count > 0 ? ((int)JobChangeSpot.Skill, View.Skills[0].Place) : default;
    public override string PadWord(PlaceHit hit) => null;
}

/// <summary>The preview of a job drawn by the engine, on the stage of the dialogs.</summary>
public sealed class JobChangeWindowHost : PlacedWindowHost
{
    public readonly JobChangeWindow Window;

    public JobChangeWindowHost(JobChangeDialogController c) : this(c, new JobChangeWindow(new JobChangeView())) { }

    JobChangeWindowHost(JobChangeDialogController c, JobChangeWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
    }

    protected override bool Fits => true;

    protected override void ShowTooltip(in Place at)
    {
        if (at.Part == (int)JobChangeSpot.Skill && Window.View.TipOfSkill(at.Index) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
