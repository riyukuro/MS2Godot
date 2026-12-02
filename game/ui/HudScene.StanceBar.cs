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
        StanceBar = new StanceBarController();
        stanceBar = new MovieDialog(assets, StanceBar, NewModel(), ScreenMode.PixelSize(GetWindow()));
        ui.AddChild(stanceBar);
    }
}
