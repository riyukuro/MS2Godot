namespace Ms2.Ui.Hud;

/// <summary>
/// What stands on the login screen beside the form, as the client drives it (UISceneLogin, ms2/client/ms2/uiscenelogin.cpp), whoever draws
/// it: the logo, the marks of the age it is for and the buttons in the corner. It comes once; a login takes it away and a refused one
/// brings it back.
/// </summary>
public sealed class SceneTitleView : WindowView
{
    /// <summary>The buttons that show (SetButtonFlags), and the line of the region that has one.</summary>
    public bool Exit { get; private set; }
    public bool Option { get; private set; }
    public bool Prev { get; private set; }
    public bool CopyRight { get; private set; }

    /// <summary>The title was shown: all of it is there from then on, seen or not.</summary>
    public bool Shown { get; private set; }
    public double Alpha { get; private set; } = 1;
    public double ButtonsAlpha { get; private set; }
    /// <summary>How far the logo and the marks have come in, in the frames of their clips.</summary>
    public double Frame { get; private set; }

    /// <summary>Which buttons there are changed.</summary>
    public Action Changed = static () => { };
    /// <summary>The whole is fainter or clearer.</summary>
    public Action Posed = static () => { };
    /// <summary>The stage has this size.</summary>
    public Action<double, double> Placing = static (_, _) => { };

    // the movie's: the whole goes and comes in 300 ms and the buttons come in half a second, both evenly; the logo's clip is the longest
    const double FadeTime = 0.3, ButtonTime = 0.5, Fps = 60, LongestStep = 0.05;
    /// <summary>The frame the logo's clip rests on.</summary>
    public const int LastFrame = 119;
    int fade;       // -1 while it goes, 1 while it comes back

    /// <summary>Nothing of a title that goes or is gone can be pressed.</summary>
    public bool Usable => Shown && fade >= 0 && Alpha > 0;
    public bool Moves => fade != 0 || Shown && (Frame < LastFrame || ButtonsAlpha < 1);

    /// <summary>ShowTitle (uiscenelogin.cpp, show). The background's own event asks for it a second time, which changes nothing.</summary>
    public void Show(bool exit, bool option, bool prev, bool copyRight)
    {
        if (Shown) return;
        (Shown, CopyRight, Frame, ButtonsAlpha) = (true, copyRight, 0, 0);
        Take(exit, option, prev);
    }

    /// <summary>The connect failed (failConnect): the title comes back from wherever its going had it, with the buttons of now.</summary>
    public void FailConnect(bool exit, bool option, bool prev)
    {
        if (!Shown) { Show(exit, option, prev, CopyRight); return; }
        ButtonsAlpha = 1;
        if (Alpha < 1) fade = 1;
        Take(exit, option, prev);
    }

    /// <summary>HideMovie (hide): it answers OnEndPopdown once it is gone.</summary>
    public void Hide() { fade = -1; Posed(); }

    void Take(bool exit, bool option, bool prev)
    {
        (Exit, Option, Prev) = (exit, option, prev);
        Changed();
        Posed();
    }

    /// <summary>Lets <paramref name="dt"/> seconds pass. The frame that built the screen is long and skips nothing.</summary>
    public void Advance(double dt)
    {
        dt = Math.Min(dt, LongestStep);
        if (Shown)
        {
            Frame = Math.Min(LastFrame, Frame + dt * Fps);
            ButtonsAlpha = Math.Min(1, ButtonsAlpha + dt / ButtonTime);
        }
        bool gone = false;
        if (fade != 0)
        {
            Alpha = Math.Clamp(Alpha + fade * dt / FadeTime, 0, 1);
            gone = fade < 0 && Alpha <= 0;
            if (gone || Alpha >= 1) fade = 0;
            if (gone) Changed();
        }
        Posed();
        if (gone) Tell("OnEndPopdown");
    }

    public void Press(SceneTitleSpot spot)
    {
        if (!Usable) return;
        switch (spot)
        {
            case SceneTitleSpot.Exit: Tell("OnGameExit"); break;
            case SceneTitleSpot.Option: Tell("OnGameOption"); break;
            case SceneTitleSpot.Prev: Tell("OnPrev"); break;
        }
    }
}
