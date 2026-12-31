using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The native drawing of the offer buttons (<see cref="Native.SmartPushCanvas"/>) in place of their whole movie, and when the
/// movie is shown instead: with the option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    SmartPushStripController smartPushStrip;
    Native.NativeWindowArt smartPushArt;
    Task<Native.NativeWindowArt> smartPushArtStarted;
    bool smartPushArtBroken;

    Native.NativeWindowArt SmartPushArt() =>
        PartArt(ref smartPushArt, ref smartPushArtStarted, ref smartPushArtBroken, Native.SmartPushCanvas.Movie, Native.SmartPushCanvas.Ask, "offer buttons");

    /// <summary>The dialog of the strip: without a movie, or the movie.</summary>
    MovieDialog NewSmartPush()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (Settings.OriginalInventory || smartPushArtBroken) return new MovieDialog(assets, smartPushStrip, hudModel, window);
        var dialog = new MovieDialog(assets, smartPushStrip, hudModel, window, native: NativeSmartPush.NewHost(smartPushStrip)) { PlacedByOwner = true };
        if (smartPushStrip.Native is not { } part) return dialog;
        // the dialog is made with the HUD, its pictures come behind the first frame (PrepareNoticeArts)
        part.OnceShown(() => part.Buttons.Count > 0, () =>
        {
            if (SmartPushArt() == null) { Callable.From(Again).CallDeferred(); return; }
            dialog.View.AddNative(part.Root, () => new Native.SmartPushCanvas(part, assets, smartPushArt, dialog.View.ResolveImage, what =>
            {
                RefusePart(ref smartPushArt, ref smartPushArtBroken, "offer buttons", what);
                Again();
            }));
        });
        return dialog;
        void Again() { if (IsInsideTree()) ShowSmartPush(); }
    }

    /// <summary>The option was switched: the strip is in the other form from now on, with the offers it had.</summary>
    void ShowSmartPush()
    {
        if (smartPushMovie == null || !IsInstanceValid(smartPushMovie)) return;
        if (SmartPushArt() != null == (smartPushStrip.PartHost != null)) return;
        smartPushMovie = smartPushMovie.ReplacedBy(NewSmartPush);
        smartPushManager.RefreshStrip();
    }

    /// <summary>What the offers take on a phone, in pixels; empty without one. The action key's caption and the reward toasts keep off it.</summary>
    RectD smartPushBox;

    /// <summary>The strip's motion, and on a phone its size and a place off the controls.</summary>
    void TickNativeSmartPush()
    {
        smartPushBox = default;     // the movie's row stands where it always does, and what is not there takes no room
        if (smartPushStrip?.Native is not { } part) return;
        part.Step();
        if (smartPushMovie is not { Released: false } m) return;
        part.Finger = PhoneWindows.Form == WindowForm.Phone;
        if (!part.Finger) { m.FitTo(null); return; }
        if (part.Buttons.Count == 0 || m.Host?.Entity is not AsDisplayObject at) return;
        ReadOnlySpan<RectD> below = [HudBeside(TouchHudPart.StatBar), HudBeside(TouchHudPart.CastBar), HudBeside(TouchHudPart.Buffs), HudBeside(TouchHudPart.Debuffs), HighlightRow(under: true)];
        var room = part.Room;
        var place = SmartPushPlace.Of(PhoneUi.ScreenOf(GetWindow()), m.PcPlace.Scale, room.W, room.H, HudBeside(TouchHudPart.Stick), HudBeside(TouchHudPart.Buttons), below, HudBeside(TouchHudPart.KillCount));
        smartPushBox = new(place.X, place.Y, room.W * place.Scale, room.H * place.Scale);
        m.FitTo(new FitPlace(place.Scale, place.X - (float)(at.x + room.X) * place.Scale, place.Y - (float)(at.y + room.Y) * place.Scale));
    }
}
