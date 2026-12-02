using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The stance gauge (UIStanceBar, 0x4f9a, <see cref="StanceBarController"/>), run by its movie: loaded with the game scene (the
/// load list of FUN_141ada6f0, uiservice.cpp:828, beside the cast gauge) and kept across relayouts, hidden until the own PC's
/// stance effect starts it (the own buff list feeds it, <see cref="Ms2.Ui.Skills.AdditionalBuffList.StanceBar"/>). A data set
/// without the movie (the GMS2 data ships none, nor Table/stance.xml) has no gauge.
/// </summary>
public partial class HudScene
{
    MovieDialog stanceBar;                  // uistancebar

    /// <summary>UIStanceBar's C++ side; null when the data has no uistancebar movie.</summary>
    public StanceBarController StanceBar { get; private set; }

    void StanceGauge(Control ui)
    {
        if (assets.Movies.Movie("uistancebar") == null) return;
        StanceBar = new StanceBarController { UnloadMovie = UnloadStanceBar };
        stanceBar = new MovieDialog(assets, StanceBar, NewModel(), ScreenMode.PixelSize(GetWindow()));
        ui.AddChild(stanceBar);
        if (Ms2Godot.Net.LiveSession.Instance is { } live) live.StanceBar = StanceBar;   // the field's other buff lists feed it
    }

    /// <summary>UIHeadUpDisplay::vfunc_3 of the gauge (FUN_1422dc080): its movie unloads; the controller stays, so a later
    /// stance call finds no movie and does nothing.</summary>
    void UnloadStanceBar()
    {
        if (stanceBar == null) return;
        var m = stanceBar;
        stanceBar = null;
        m.Host.Unload();
        m.QueueFree();          // no RemoveChild: it runs from _ExitTree, while the HUD's children are leaving
    }
}
