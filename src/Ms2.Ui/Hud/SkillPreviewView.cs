namespace Ms2.Ui.Hud;

/// <summary>The look at an emote: the figure that plays it, and how the player turns and nears it.</summary>
public sealed class SkillPreviewView : WindowView
{
    public const string TitleLabel = "$s_skillpreview_title";
    /// <summary>The size of the figure's picture in the original's window; every form shows it in this shape.</summary>
    public const int FigureWide = 436, FigureHigh = 610;

    /// <summary>What the window shows is other.</summary>
    public Action Moved = static () => { };
    /// <summary>The figure stands in the window.</summary>
    public bool FigureShown { get; private set; }
    public void ShowFigure(bool on) { FigureShown = on; Moved(); }

    public void Hold(int button) => Tell("onAvatarMouseDown", button);
    /// <summary>How far the mouse is from where it was put down; only the right button turns the figure.</summary>
    public void Turn(int button, double byX, double byY) => Tell("onAvatarMouseMove", byX, byY, button);
    public void Free() => Tell("onAvatarMouseUp");
    /// <summary>The same reports for a finger.</summary>
    public FigureGrip Grip => grip ??= new((name, args) => Tell(name, args));
    FigureGrip grip;
    public void Zoom(int steps) => Tell("onAvatarMouseWheel", steps);
    /// <summary>The window comes over the others.</summary>
    public void ToFront() => Tell("OnTopMostLayer");
}
