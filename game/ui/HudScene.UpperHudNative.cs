using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The native drawing of the bar at the top (<see cref="Native.UpperHudCanvas"/>) in place of its whole movie, and when the
/// movie is shown instead: with the option "Original windows", when the player's UI packs lack a part, or in a client whose search
/// button opens a field to type in.</summary>
public partial class HudScene
{
    Native.NativeWindowArt upperHudArt;
    Task<Native.NativeWindowArt> upperHudArtStarted;
    bool upperHudArtBroken;

    /// <summary>The bar is there in the field's first frame: its pictures are read beside the other parts'.</summary>
    void PrepareUpperHudArt()
    {
        if (Settings.OriginalInventory || assets == null) return;
        if (!upperHudArtBroken && upperHudArt == null)
            upperHudArtStarted ??= Native.NativeWindowArt.StartPart(assets, Native.UpperHudCanvas.Movie, Native.UpperHudCanvas.Ask);
    }

    Native.NativeWindowArt UpperHudArt() => !UpperHudController.HasNative(upperHudModel) ? null :
        PartArt(ref upperHudArt, ref upperHudArtStarted, ref upperHudArtBroken, Native.UpperHudCanvas.Movie, Native.UpperHudCanvas.Ask, "top bar");

    /// <summary>The dialog of the bar: without a movie, or the movie.</summary>
    MovieDialog NewUpperHud()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (UpperHudArt() == null) return new MovieDialog(assets, upperHudSide, upperHudModel, window);
        var dialog = new MovieDialog(assets, upperHudSide, upperHudModel, window, native: NativeUpperHud.NewHost(upperHudSide)) { PlacedByOwner = true };
        if (upperHudSide.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.UpperHudCanvas(upperHudSide, assets, upperHudArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref upperHudArt, ref upperHudArtBroken, "top bar", what);
            if (IsInsideTree()) ShowUpperHud();
        }));
        return dialog;
    }

    /// <summary>The option was switched: the bar is in the other form from now on.</summary>
    void ShowUpperHud()
    {
        if (upperHud == null || !IsInstanceValid(upperHud)) return;
        if (UpperHudArt() != null == (upperHudSide.PartHost != null)) return;
        upperHud = upperHud.ReplacedBy(NewUpperHud);
    }

    /// <summary>The bar's lights, and on a phone its size and a place off what stands in the corners.</summary>
    void TickNativeUpperHud()
    {
        if (upperHudSide?.Native is not { } part) return;
        part.Step();
        if (upperHud is not { Released: false } m) return;
        part.Finger = PhoneWindows.Form == WindowForm.Phone;
        if (!part.Finger) { m.FitTo(null); return; }
        if (m.Folded || m.Host?.Entity is not AsDisplayObject at) return;
        // each button of the ring by itself: nothing is in the corners of the box round them
        Span<RectD> corners = stackalloc RectD[8 + (int)TouchButton.Cancel];
        int n = 0;
        foreach (var beside in (ReadOnlySpan<RectD>)[TickerBeside(TouchHudPart.QuestStrip), TickerBeside(TouchHudPart.Quests), TickerBeside(TouchHudPart.ChatLine), TickerBeside(TouchHudPart.Minimap), TickerBeside(TouchHudPart.Portrait), TickerBeside(TouchHudPart.Notice),
            TickerBeside(TouchHudPart.Navigator), TickerBeside(TouchHudPart.Stick)]) corners[n++] = beside;
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            if (touchLayout.Radius(b) is > 0 and var r) corners[n++] = new(touchLayout.X(b) - r, touchLayout.Y(b) - r, 2 * r, 2 * r);
        ReadOnlySpan<RectD> middle = [TouchBossAway ? default : TickerBeside(TouchHudPart.BossBar), KillCountShown ? TickerBeside(TouchHudPart.KillCount) : default];
        var place = UpperHudPlace.Of(PhoneUi.ScreenOf(GetWindow()), m.PcPlace.Scale, corners[..n], middle);
        part.Widest = place.Widest;
        m.FitTo(new FitPlace(place.Scale, place.X - (float)at.x * place.Scale, place.Y - (float)at.y * place.Scale));
    }

    /// <summary>Whether a kill count is seen; its view is up all the time, and on a phone its place is kept as well. 0 B.</summary>
    internal bool KillCountShown => MovieDialog.IsViewShown(killCount) && KillCount is { } kills && (kills.Counter?.Showing ?? kills.Shown > 0);
}
