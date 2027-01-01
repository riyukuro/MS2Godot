using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui;

/// <summary>The bars, texts and skip prompt of a cut scene drawn by the engine in place of their movie, and when the movie is shown
/// instead: with the option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    Native.NativeWindowArt cinematicArt;
    Task<Native.NativeWindowArt> cinematicArtStarted;
    bool cinematicArtBroken;

    void PrepareCinematicArt()
    {
        if (!Settings.OriginalInventory && cinematicArt == null && cinematicArtStarted == null && !cinematicArtBroken)
            cinematicArtStarted = Native.NativeWindowArt.StartNotice(assets, Native.CutSceneCanvas.Movie, Native.CutSceneCanvas.Ask);
    }

    Native.NativeWindowArt CinematicArt() =>
        PartArt(ref cinematicArt, ref cinematicArtStarted, ref cinematicArtBroken, Native.CutSceneCanvas.Movie, Native.CutSceneCanvas.Ask, "cut scene");

    MovieDialog NewCinematic(CutSceneCinematicController c)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (CinematicArt() == null) return new MovieDialog(assets, c, hudModel, window);
        var dialog = new MovieDialog(assets, c, hudModel, window, native: NativeCutScene.NewHost(c));
        if (c.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.CutSceneCanvas(part, assets, cinematicArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref cinematicArt, ref cinematicArtBroken, "cut scene", what);
            if (IsInsideTree()) ShowCinematic();
        }));
        cinematicScreen = default;
        return dialog;
    }

    /// <summary>The option was switched, or the pictures are missing: the scene goes on in the other form.</summary>
    void ShowCinematic()
    {
        if (cinematicMovie == null || cinematicPane is not { } c || !IsInstanceValid(cinematicMovie)) return;
        if (CinematicArt() != null == (c.PartHost != null)) return;
        cinematicMovie = cinematicMovie.ReplacedBy(() => NewCinematic(c));
    }

    const double LettersOverLeast = 1.07;      // the prompt is read at a glance, over a moving picture

    ((int, int, int, int, int) Layout, int Text, RectD Room, bool Phone) cinematicScreen;

    /// <summary>Per frame. On a phone the words and the prompt keep clear of the cut-out, and a finger meets the prompt.</summary>
    void TickNativeCinematic()
    {
        if (cinematicPane?.Native is not { } part || cinematicMovie is not { Visible: true, View: not null } m) return;
        bool phone = PhoneHelps;
        var screen = (phone ? PhoneUi.ScreenOf(GetWindow()).Layout : default, Settings.TextSize, part.Room, phone);
        if (!screen.Equals(cinematicScreen))
        {
            cinematicScreen = screen;
            if (!phone) part.SetPhone(null, 1);
            else
            {
                var metrics = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth);
                double unit = Math.Abs(m.View.GetGlobalTransformWithCanvas().Scale.X) * part.Scale;
                double read = unit <= 0 ? 1 : LettersOverLeast * metrics.Least / (NativeCutScene.PromptLetter * unit), press = unit <= 0 ? 1 : metrics.Tap / (NativeCutScene.PromptPress * unit);
                part.SetPhone(SafeRoomOf(m), Math.Max(1, Math.Ceiling(Math.Max(read, press) * 20) / 20), Math.Ceiling(read * 20) / 20, unit <= 0 ? 0 : metrics.Least / unit);
            }
        }
        part.ShowKey(!phone || !Ms2.Formats.World.TouchWords.On);
        part.Step();
    }
}
