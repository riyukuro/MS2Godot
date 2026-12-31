using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The fight meters drawn by the engine in place of their movies, and when a movie is shown instead: with the option "Original
/// windows", or when the player's UI packs lack a part. A meter that is open changes its view and keeps its controller.</summary>
public partial class HudScene
{
    static DrawnLook MeterLook(string movie) => new(movie, pics => Native.DamageMeterCanvas.Ask(movie, pics, movie != Native.DamageMeterCanvas.ChaosMovie && ExtendedHost.CountsFights));

    readonly DrawnLook partyMeterLook = MeterLook(Native.DamageMeterCanvas.PartyMovie), chaosMeterLook = MeterLook(Native.DamageMeterCanvas.ChaosMovie),
        ownMeterLook = MeterLook(Native.DamageMeterCanvas.OwnMovie);

    DrawnLook[] MeterLooks => meterLooks ??= [partyMeterLook, chaosMeterLook, ownMeterLook];
    DrawnLook[] meterLooks;

    MovieDialog NewMeterView(PartyDpsController c, DrawnLook look) => NewMeterView(c, look, false, () => c.Native);
    MovieDialog NewMeterView(IndividualDpsController c) => NewMeterView(c, ownMeterLook, true, () => c.Native);

    MovieDialog NewMeterView(UiController c, DrawnLook look, bool single, Func<NativeDamageMeter> made)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (BoardArt(look) is not { } art) return new MovieDialog(assets, c, menuModel, window);
        var m = new MovieDialog(assets, c, menuModel, window, native: NativeDamageMeter.NewHost(c, single));
        var meter = made();
        meter.Touch = touchPlaced;
        meter.Resized = MeasureTouchPlacesAgain;
        meter.Opened = () =>
        {
            FoldFor(meter, partyDps?.Native);
            FoldFor(meter, chaosDps?.Native);
            FoldFor(meter, individualDps?.Native);
        };
        var view = m.View;
        view.AddNative(meter.Root, () => new Native.DamageMeterCanvas(meter, look.Movie, assets, art, view.ResolveImage, what =>
        {
            RefuseBoardArt(look, what);
            if (IsInsideTree()) ShowMeters();
        }));
        return m;
    }

    /// <summary>One meter is open at a time on a phone.</summary>
    static void FoldFor(NativeDamageMeter opened, NativeDamageMeter other) { if (other != opened) other?.Fold(); }

    NativeDamageMeter TouchMeter(TouchHudPart part) => part == TouchHudPart.OwnMeter ? individualDps?.Native : PartyDpsOpen ? partyDps.Native : chaosDps?.Native;

    /// <summary>The meters have the form for fingers while the touch controls place them.</summary>
    void SetMeterTouch(bool on)
    {
        if (partyDps?.Native is { } party) party.Touch = on;
        if (chaosDps?.Native is { } chaos) chaos.Touch = on;
        if (individualDps?.Native is { } own) own.Touch = on;
    }

    /// <summary>Gives the open meters to their canvases or back to their movies, by the option.</summary>
    void ShowMeters()
    {
        if (PartyDpsOpen && Switches(partyDps, partyDpsMovie, partyMeterLook)) partyDpsMovie = partyDpsMovie.ReplacedBy(() => NewMeterView(partyDps, partyMeterLook));
        if (ChaosDpsOpen && Switches(chaosDps, chaosDpsMovie, chaosMeterLook)) chaosDpsMovie = chaosDpsMovie.ReplacedBy(() => NewMeterView(chaosDps, chaosMeterLook));
        if (IndividualDpsOpen && Switches(individualDps, individualDpsMovie, ownMeterLook)) individualDpsMovie = individualDpsMovie.ReplacedBy(() => NewMeterView(individualDps));

        bool Switches(UiController c, MovieDialog m, DrawnLook look) => IsInstanceValid(m) && BoardArt(look) != null != (c.PartHost != null);
    }
}
