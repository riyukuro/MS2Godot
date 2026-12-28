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
        stanceBar = NewStanceBar();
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

    // ---- the gauge drawn by the engine in place of the movie, by the option "Original windows"

    Native.NativeWindowArt stanceArt;
    Task<Native.NativeWindowArt> stanceArtStarted;
    bool stanceArtBroken;

    Native.NativeWindowArt StanceArt() =>
        PartArt(ref stanceArt, ref stanceArtStarted, ref stanceArtBroken, Native.StanceBarCanvas.Movie, Native.StanceBarCanvas.Ask, "stance gauge");

    /// <summary>The dialog of the gauge: without a movie, or the movie.</summary>
    MovieDialog NewStanceBar()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (StanceArt() == null) return new MovieDialog(assets, StanceBar, NewModel(), window);
        var dialog = new MovieDialog(assets, StanceBar, NewModel(), window, native: NativeStanceBar.NewHost(StanceBar));
        var part = StanceBar.Bar;
        dialog.View.AddNative(part.Root, () => new Native.StanceBarCanvas(part, assets, stanceArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref stanceArt, ref stanceArtBroken, "stance gauge", what);
            if (IsInsideTree()) ShowStanceBar();
        }));
        return dialog;
    }

    /// <summary>Gives the gauge to the canvas or back to the movie, by the option; a stance that holds goes on.</summary>
    void ShowStanceBar()
    {
        if (stanceBar == null || !IsInstanceValid(stanceBar)) return;
        if (StanceArt() != null == (StanceBar.PartHost != null)) return;
        stanceBar = stanceBar.ReplacedBy(NewStanceBar);
    }
}
