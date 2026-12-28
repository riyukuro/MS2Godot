using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum SkillPreviewSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Figure }

/// <summary>The look at an emote for a mouse, in the places of the original's: the right button turns the figure, the wheel nears it.</summary>
public sealed class SkillPreviewWindow : PlacedWindow
{
    public const double Wide = 474, High = 701, FigureX = 19, FigureY = 70, CloseX = 434, CloseY = 16;

    static readonly PressSounds sounds = PressSounds.Of(
        (SkillPreviewSpot.None, "nothing"), (SkillPreviewSpot.Body, "the panel"), (SkillPreviewSpot.Bar, "the title bar"), (SkillPreviewSpot.Figure, "the figure, which is only turned"));

    public SkillPreviewView View { get; }

    public SkillPreviewWindow(SkillPreviewView view)
    {
        View = view;
        view.CentredSize = (Wide, High + 11);
        view.Moved = () => Relay(PlacedMarks.All & ~PlacedMarks.Own);
        view.Back = Back;
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 50;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)SkillPreviewSpot.Figure, 0, FigureX, FigureY, SkillPreviewView.FigureWide, SkillPreviewView.FigureHigh, 0, false, FingerHit.None, false);
        into.Add((int)SkillPreviewSpot.Close, 0, CloseX, CloseY, 26, 27, 0, false, FingerHit.Target, true);
    }

    protected override void Click(PlaceHit hit, bool shift) { }
    protected override int FigurePart => View.FigureShown ? (int)SkillPreviewSpot.Figure : -1;
    protected override void FigureHeld(int button) => View.Hold(button);
    protected override void FigureDragged(int button, double fromX, double fromY) => View.Turn(button, fromX, fromY);
    protected override void FigureFreed() => View.Free();
    protected override void FigureWheeled(int steps) => View.Zoom(steps);

    public override (int Part, int Index) PadFirst => ((int)SkillPreviewSpot.Close, 0);
}
